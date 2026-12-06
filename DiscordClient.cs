using System;
using System.Diagnostics;
using System.Text;
using DiscordRPC;
using DiscordRPC.Logging;
using DiscordRPC.Message;

namespace MusicBeePlugin
{
    /// <summary>
    /// Thin, thread-safe wrapper around <see cref="DiscordRpcClient"/>.
    /// All setters only modify a local presence object; nothing is sent until <see cref="UpdatePresence"/>.
    /// </summary>
    public class DiscordClient
    {
        private readonly object _lock = new object();
        private DiscordRpcClient _client;
        private readonly RichPresence _presence;
        private string _clientId;
        private volatile bool _isConnected;
        private Action _toInvokeWhenReady;

        public DiscordClient()
        {
            _presence = new RichPresence
            {
                Assets = new Assets(),
                Type = ActivityType.Listening,
                StatusDisplay = StatusDisplayType.Details
            };
        }

        public bool IsConnected => _isConnected;

        public void InitialiseDiscordRpc(string clientId)
        {
            // Dispose a previous client before creating a new one, otherwise we leak pipes/threads.
            DisposeClient(TakeClient());

            lock (_lock)
            {
                _clientId = clientId;
                _client = new DiscordRpcClient(clientId, logger: new DebugLogger(LogLevel.Warning));
                _client.OnError += ErrorCallback;
                _client.OnClose += DisconnectedCallback;
                _client.OnReady += ReadyCallback;
                _client.OnConnectionFailed += ConnectionFailedCallback;
                // The library keeps retrying the connection on its own (e.g. when Discord is started after MusicBee).
                _client.ShutdownOnly = true;
                _client.SkipIdenticalPresence = true;
                _client.Initialize();
            }
        }

        public void SetClientId(string clientId)
        {
            if (string.IsNullOrWhiteSpace(clientId) || clientId == _clientId)
            {
                return;
            }

            Close(true);
            InitialiseDiscordRpc(clientId);
            // The presence is sent again from the Ready callback once connected.
        }

        public void ConfigureToInvokeWhenReady(Action delegateToInvoke)
        {
            _toInvokeWhenReady += delegateToInvoke;
        }

        public void SetActivityType(int type)
        {
            lock (_lock)
            {
                _presence.Type = Enum.IsDefined(typeof(ActivityType), type) ? (ActivityType)type : ActivityType.Listening;
            }
        }

        public void SetStatusDisplay(int display)
        {
            lock (_lock)
            {
                _presence.StatusDisplay = Enum.IsDefined(typeof(StatusDisplayType), display)
                    ? (StatusDisplayType)display
                    : StatusDisplayType.Details;
            }
        }

        public void SetTrackNumbers(int current, int totalTracks, string partyId)
        {
            lock (_lock)
            {
                if (current > totalTracks || totalTracks <= 0 || current <= 0)
                {
                    _presence.Party = null;
                    return;
                }

                _presence.Party = new Party
                {
                    // Stable id per album, so identical presences can be skipped instead of re-sent every time.
                    ID = string.IsNullOrEmpty(partyId) ? "musicbee" : partyId,
                    Max = totalTracks,
                    Size = current
                };
            }
        }

        /// <summary>
        /// Set up to two buttons (label, url). Invalid or empty entries are skipped.
        /// Note: Discord does not show your own activity buttons to you, only to others.
        /// </summary>
        public void SetButtons(params (string label, string url)[] buttons)
        {
            var list = new System.Collections.Generic.List<Button>();
            foreach (var (label, url) in buttons)
            {
                if (list.Count == 2) break;
                var safeLabel = TruncateBytes(label?.Trim(), 31);
                if (string.IsNullOrWhiteSpace(safeLabel) || string.IsNullOrWhiteSpace(url)) continue;
                try
                {
                    list.Add(new Button { Label = PadLabel(safeLabel), Url = url });
                }
                catch (Exception e)
                {
                    Debug.WriteLine($"DiscordBee: skipping invalid button '{label}': {e.Message}");
                }
            }

            lock (_lock)
            {
                _presence.Buttons = list.Count == 0 ? null : list.ToArray();
            }
        }

        public void ClearAssets()
        {
            lock (_lock)
            {
                _presence.Assets.LargeImageKey = null;
                _presence.Assets.LargeImageText = null;
                _presence.Assets.SmallImageKey = null;
                _presence.Assets.SmallImageText = null;
            }
        }

        public void SetLargeAssets(string key, string text)
        {
            lock (_lock)
            {
                _presence.Assets.LargeImageKey = SanitizeKey(key);
                _presence.Assets.LargeImageText = PadString(text);
            }
        }

        public void SetLargeImageKey(string key)
        {
            lock (_lock)
            {
                _presence.Assets.LargeImageKey = SanitizeKey(key);
            }
        }

        public void SetSmallAssets(string key, string text)
        {
            lock (_lock)
            {
                _presence.Assets.SmallImageKey = SanitizeKey(key);
                _presence.Assets.SmallImageText = PadString(text);
            }
        }

        /// <summary>
        /// Set start and/or end of the track. With both set (and the "Listening" type) Discord shows a progress bar.
        /// </summary>
        public void SetTimestamps(DateTime? startUtc, DateTime? endUtc)
        {
            lock (_lock)
            {
                if (startUtc == null && endUtc == null)
                {
                    _presence.Timestamps = null;
                    return;
                }

                _presence.Timestamps = new Timestamps { Start = startUtc, End = endUtc };
            }
        }

        public void ClearTime()
        {
            lock (_lock)
            {
                _presence.Timestamps = null;
            }
        }

        public void SetState(string state)
        {
            lock (_lock)
            {
                _presence.State = PadString(state);
            }
        }

        public void SetDetails(string details)
        {
            lock (_lock)
            {
                _presence.Details = PadString(details);
            }
        }

        public void UpdatePresence()
        {
            lock (_lock)
            {
                if (_client == null || _client.IsDisposed || !_isConnected) return;
                try
                {
                    // Send a copy so later changes to our object can't race with the RPC thread.
                    _client.SetPresence(_presence.Clone());
                }
                catch (Exception e)
                {
                    Debug.WriteLine($"DiscordBee: failed to set presence: {e}");
                }
            }
        }

        public void Close(bool disposeClient = false)
        {
            lock (_lock)
            {
                try
                {
                    if (_client != null && !_client.IsDisposed) _client.ClearPresence();
                }
                catch (Exception e)
                {
                    Debug.WriteLine($"DiscordBee: failed to clear presence: {e.Message}");
                }
            }

            if (disposeClient)
            {
                DisposeClient(TakeClient());
            }
        }

        /// <summary>Detach the current client under the lock so it can be disposed outside of it.</summary>
        private DiscordRpcClient TakeClient()
        {
            lock (_lock)
            {
                var client = _client;
                _client = null;
                _isConnected = false;
                return client;
            }
        }

        private void DisposeClient(DiscordRpcClient client)
        {
            if (client == null) return;
            client.OnError -= ErrorCallback;
            client.OnClose -= DisconnectedCallback;
            client.OnReady -= ReadyCallback;
            client.OnConnectionFailed -= ConnectionFailedCallback;
            try
            {
                if (!client.IsDisposed) client.Dispose();
            }
            catch (Exception e)
            {
                Debug.WriteLine($"DiscordBee: failed to dispose client: {e.Message}");
            }
        }

        #region Utilities

        private static string PadLabel(string label)
        {
            // Discord rejects 1-character strings; the blank char is 3 bytes, keep within 31.
            return label.Length < 2 ? TruncateBytes(label, 28) + "⠀" : label;
        }

        private static string TruncateBytes(string input, int maxBytes)
        {
            if (string.IsNullOrEmpty(input) || Encoding.UTF8.GetByteCount(input) <= maxBytes) return input;
            var buffer = new byte[maxBytes];
            var chars = input.ToCharArray();
            Encoding.UTF8.GetEncoder().Convert(chars, 0, chars.Length, buffer, 0, buffer.Length,
                true, out _, out var bytesUsed, out _);
            return Encoding.UTF8.GetString(buffer, 0, bytesUsed).TrimEnd();
        }

        private static string SanitizeKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            key = key.Trim();
            // Discord limit for image keys / external image URLs.
            return key.Length > 256 ? null : key;
        }

        /// <summary>
        /// Discord allows only strings with a min length of 2 or the update fails,
        /// so add an invisible character (Braille blank, which .Trim() keeps) if it is shorter.
        /// Discord also disallows strings longer than 128 chars/bytes so handle that as well.
        /// </summary>
        private static string PadString(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            input = input.Trim();
            if (input.Length < 2)
            {
                return input + "⠀";
            }

            if (Encoding.UTF8.GetByteCount(input) <= 128) return input;

            // Cut at 125 bytes (without splitting a character) and add an ellipsis (3 bytes).
            var buffer = new byte[125];
            var inputChars = input.ToCharArray();
            Encoding.UTF8.GetEncoder().Convert(
                inputChars, 0, inputChars.Length,
                buffer, 0, buffer.Length,
                true, out _, out var bytesUsed, out _);
            return Encoding.UTF8.GetString(buffer, 0, bytesUsed).TrimEnd() + "…";
        }
        #endregion

        #region Event Handlers

        private static void ErrorCallback(object sender, ErrorMessage e)
        {
            Debug.WriteLine($"DiscordBee: Discord error {e.Code}: {e.Message}");
        }

        private void DisconnectedCallback(object sender, CloseMessage c)
        {
            Debug.WriteLine($"DiscordBee: disconnected {c.Code}: {c.Reason}");
            _isConnected = false;
        }

        private void ReadyCallback(object sender, ReadyMessage args)
        {
            Debug.WriteLine($"DiscordBee: connected to Discord as {args.User?.Username}");
            _isConnected = true;
            try
            {
                _toInvokeWhenReady?.Invoke();
            }
            catch (Exception e)
            {
                Debug.WriteLine($"DiscordBee: ready handler failed: {e}");
            }
        }

        private void ConnectionFailedCallback(object sender, ConnectionFailedMessage e)
        {
            // Previously this re-created the whole client on every failed attempt (leaking a client each time).
            // DiscordRpcClient already retries by itself, so we only track the state here.
            Debug.WriteLine($"DiscordBee: connection failed on pipe {e.FailedPipe}");
            _isConnected = false;
        }
        #endregion
    }
}
