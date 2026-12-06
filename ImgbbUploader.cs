using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MusicBeePlugin
{
    /// <summary>
    /// Uploads album covers to imgbb (https://imgbb.com) so Discord can show them as the large image.
    /// Uploaded URLs are cached on disk by image hash, so every cover is uploaded only once.
    /// </summary>
    public class ImgbbUploader
    {
        private const string Endpoint = "https://api.imgbb.com/1/upload";
        private const int MaxImageSize = 512; // Discord shows the large image at ~120px, 512px is plenty.

        private static readonly HttpClient Http;

        private readonly string _cachePath;
        private readonly object _lock = new object();
        private readonly Dictionary<string, string> _cache;
        private readonly Dictionary<string, Task<string>> _inFlight = new Dictionary<string, Task<string>>();
        private readonly Dictionary<string, DateTime> _failedUntil = new Dictionary<string, DateTime>();

        public string LastError { get; private set; }

        static ImgbbUploader()
        {
            // MusicBee may run with an old default TLS setting; imgbb requires TLS 1.2+.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            Http.DefaultRequestHeaders.UserAgent.ParseAdd("DiscordBee-MusicBee-Plugin");
        }

        public ImgbbUploader(string cachePath)
        {
            _cachePath = cachePath;
            _cache = LoadCache(cachePath);
        }

        public int CacheCount
        {
            get { lock (_lock) return _cache.Count; }
        }

        public static string ComputeHash(byte[] data)
        {
            using (var sha = SHA1.Create())
            {
                return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
            }
        }

        public string GetCachedUrl(string hash)
        {
            if (string.IsNullOrEmpty(hash)) return null;
            lock (_lock)
            {
                return _cache.TryGetValue(hash, out var url) ? url : null;
            }
        }

        /// <summary>
        /// Upload (once) the given image. Returns the direct image URL, or null on failure.
        /// Concurrent calls for the same hash share one upload; failures are not retried for a minute.
        /// </summary>
        public Task<string> UploadAsync(byte[] imageData, string hash, string apiKey, string name)
        {
            if (imageData == null || imageData.Length == 0 || string.IsNullOrWhiteSpace(apiKey))
                return Task.FromResult<string>(null);

            lock (_lock)
            {
                if (_cache.TryGetValue(hash, out var cached)) return Task.FromResult(cached);
                if (_inFlight.TryGetValue(hash, out var running)) return running;
                if (_failedUntil.TryGetValue(hash, out var until) && until > DateTime.UtcNow)
                    return Task.FromResult<string>(null);

                var task = Task.Run(() => DoUploadAsync(imageData, hash, apiKey.Trim(), name));
                _inFlight[hash] = task;
                return task;
            }
        }

        private async Task<string> DoUploadAsync(byte[] imageData, string hash, string apiKey, string name)
        {
            try
            {
                var prepared = PrepareImage(imageData);
                using (var form = new MultipartFormDataContent())
                {
                    form.Add(new StringContent(apiKey), "key");
                    form.Add(new StringContent(Convert.ToBase64String(prepared)), "image");
                    var safeName = SanitizeName(name);
                    if (!string.IsNullOrEmpty(safeName)) form.Add(new StringContent(safeName), "name");

                    using (var response = await Http.PostAsync(Endpoint, form).ConfigureAwait(false))
                    {
                        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        var url = ParseUrl(body, out var error);
                        if (!response.IsSuccessStatusCode || url == null)
                        {
                            throw new InvalidOperationException(
                                $"imgbb upload failed ({(int)response.StatusCode}): {error ?? body}");
                        }

                        lock (_lock)
                        {
                            _cache[hash] = url;
                            _failedUntil.Remove(hash);
                            SaveCache();
                        }

                        LastError = null;
                        return url;
                    }
                }
            }
            catch (Exception e)
            {
                LastError = e.Message;
                Debug.WriteLine("DiscordBee: " + e);
                lock (_lock)
                {
                    _failedUntil[hash] = DateTime.UtcNow.AddMinutes(1);
                }

                return null;
            }
            finally
            {
                lock (_lock)
                {
                    _inFlight.Remove(hash);
                }
            }
        }

        public void ClearCache()
        {
            lock (_lock)
            {
                _cache.Clear();
                _failedUntil.Clear();
                SaveCache();
            }
        }

        #region Helpers

        internal static string ParseUrl(string json, out string error)
        {
            error = null;
            try
            {
                var obj = JObject.Parse(json);
                var url = (string)obj.SelectToken("data.url") ?? (string)obj.SelectToken("data.image.url");
                if (!string.IsNullOrEmpty(url)) return url;
                error = (string)obj.SelectToken("error.message") ?? (string)obj.SelectToken("status_txt");
            }
            catch (JsonException)
            {
                error = "invalid response from imgbb";
            }

            return null;
        }

        /// <summary>Downscale big covers to a JPEG of at most 512x512 to keep uploads small and fast.</summary>
        internal static byte[] PrepareImage(byte[] data)
        {
            try
            {
                using (var input = new MemoryStream(data))
                using (var image = Image.FromStream(input))
                {
                    var isJpegOrPng = image.RawFormat.Equals(ImageFormat.Jpeg) || image.RawFormat.Equals(ImageFormat.Png);
                    if (image.Width <= MaxImageSize && image.Height <= MaxImageSize && isJpegOrPng)
                    {
                        return data;
                    }

                    var scale = Math.Min(1.0, Math.Min((double)MaxImageSize / image.Width, (double)MaxImageSize / image.Height));
                    var width = Math.Max(1, (int)Math.Round(image.Width * scale));
                    var height = Math.Max(1, (int)Math.Round(image.Height * scale));

                    using (var bitmap = new Bitmap(width, height))
                    {
                        using (var g = Graphics.FromImage(bitmap))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.Clear(Color.Black);
                            g.DrawImage(image, 0, 0, width, height);
                        }

                        var encoder = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                        using (var parameters = new EncoderParameters(1))
                        using (var output = new MemoryStream())
                        {
                            parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                            bitmap.Save(output, encoder, parameters);
                            return output.ToArray();
                        }
                    }
                }
            }
            catch (Exception e) when (e is ArgumentException || e is ExternalException || e is OutOfMemoryException)
            {
                // Not an image System.Drawing understands (e.g. webp): let imgbb deal with the original.
                return data;
            }
        }

        private static string SanitizeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var sb = new StringBuilder();
            foreach (var c in name)
            {
                if (char.IsLetterOrDigit(c)) sb.Append(c);
                else if (c == ' ' || c == '-' || c == '_') sb.Append('_');
            }

            var result = sb.ToString().Trim('_');
            return result.Length > 64 ? result.Substring(0, 64) : result;
        }

        private static Dictionary<string, string> LoadCache(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch (Exception e)
            {
                Debug.WriteLine("DiscordBee: could not read imgbb cache: " + e.Message);
            }

            return new Dictionary<string, string>();
        }

        // Must be called while holding _lock.
        private void SaveCache()
        {
            try
            {
                var dir = Path.GetDirectoryName(_cachePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var tmp = _cachePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(_cache, Formatting.Indented));
                if (File.Exists(_cachePath)) File.Delete(_cachePath);
                File.Move(tmp, _cachePath);
            }
            catch (Exception e)
            {
                Debug.WriteLine("DiscordBee: could not write imgbb cache: " + e.Message);
            }
        }
        #endregion
    }
}
