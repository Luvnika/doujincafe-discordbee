using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace MusicBeePlugin
{
    public partial class Plugin
    {
        private MusicBeeApiInterface _mbApiInterface;
        private readonly PluginInfo _about = new PluginInfo();
        private DiscordClient _rpcClient;
        private LayoutHandler _layoutHandler;
        private Settings _settings;
        private SettingsWindow _settingsWindow;
        private ImgbbUploader _imgbb;
        private Timer _positionTimer;

        private readonly object _updateLock = new object();

        // Artwork of the current track (loaded once per track, not on every presence update).
        private string _artworkTrackUrl;
        private byte[] _artworkData;
        private string _artworkHash;

        // Used to detect seeking: the start time we last sent to Discord.
        private DateTime? _sentTrackStartUtc;
        private PlayState _lastPlayState = PlayState.Undefined;

        public PluginInfo Initialise(IntPtr apiInterfacePtr)
        {
            _mbApiInterface = new MusicBeeApiInterface();
            _mbApiInterface.Initialise(apiInterfacePtr);
            _about.PluginInfoVersion = PluginInfoVersion;
            _about.Name = "DiscordBee";
            _about.Description = "Update your Discord Profile with the currently playing track (doujincafe fork, imgbb covers)";
            _about.Author = "Stefan Lengauer, doujincafe and contributors";
            _about.TargetApplication = "";   // current only applies to artwork, lyrics or instant messenger name that appears in the provider drop down selector or target Instant Messenger
            _about.Type = PluginType.General;
            _about.VersionMajor = 1;  // your plugin version
            _about.VersionMinor = 6;
            _about.Revision = 0;
            _about.MinInterfaceVersion = MinInterfaceVersion;
            _about.MinApiRevision = MinApiRevision;
            _about.ReceiveNotifications = (ReceiveNotificationFlags.PlayerEvents | ReceiveNotificationFlags.TagEvents);
            _about.ConfigurationPanelHeight = 0;   // height in pixels that musicbee should reserve in a panel for config settings. When set, a handle to an empty panel will be passed to the Configure function

            var storageDir = Path.Combine(_mbApiInterface.Setting_GetPersistentStoragePath(), _about.Name);
            var settingsFilePath = Path.Combine(storageDir, _about.Name + ".settings");

            _settings = Settings.GetInstance(settingsFilePath);
            _imgbb = new ImgbbUploader(Path.Combine(storageDir, "imgbb-cache.json"));
            _settingsWindow = new SettingsWindow(this, _settings);

            // Match least number of chars possible but min 1
            _layoutHandler = new LayoutHandler(new Regex("\\[(.+?)\\]"));

            _rpcClient = new DiscordClient();
            _rpcClient.ConfigureToInvokeWhenReady(() => SafeUpdate());
            _rpcClient.InitialiseDiscordRpc(_settings.ClientId);

            // MusicBee has no "seek" notification, so check every few seconds whether the position jumped.
            _positionTimer = new Timer(_ => CheckForSeek(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(3));

            Debug.WriteLine(_about.Name + " loaded");

            return _about;
        }

        public string GetVersionString()
        {
            return $"{_about.VersionMajor}.{_about.VersionMinor}.{_about.Revision}";
        }

        internal ImgbbUploader Imgbb => _imgbb;

        public bool Configure(IntPtr panelHandle)
        {
            _settingsWindow.Show();
            _settingsWindow.BringToFront();
            return true;
        }

        // called by MusicBee when the user clicks Apply or Save in the MusicBee Preferences screen.
        // its up to you to figure out whether anything has changed and needs updating
        public void SaveSettings()
        {
            ApplySettings();
        }

        /// <summary>Save settings and apply them immediately (no MusicBee restart needed).</summary>
        public void ApplySettings()
        {
            _settings.Save();
            _rpcClient.SetClientId(_settings.ClientId);
            SafeUpdate();
        }

        // MusicBee is closing the plugin (plugin is being disabled by user or MusicBee is shutting down)
        public void Close(PluginCloseReason reason)
        {
            _positionTimer?.Dispose();
            _positionTimer = null;
            _rpcClient.Close(true);
        }

        // uninstall this plugin - clean up any persisted files
        public void Uninstall()
        {
            _imgbb?.ClearCache();
            try
            {
                var cacheFile = Path.Combine(Path.Combine(_mbApiInterface.Setting_GetPersistentStoragePath(), _about.Name), "imgbb-cache.json");
                if (File.Exists(cacheFile)) File.Delete(cacheFile);
            }
            catch (Exception e)
            {
                Debug.WriteLine("DiscordBee: " + e.Message);
            }

            _settings.Delete();
        }

        // receive event notifications from MusicBee
        // you need to set about.ReceiveNotificationFlags = PlayerEvents to receive all notifications, and not just the startup event
        public void ReceiveNotification(string sourceFileUrl, NotificationType type)
        {
            switch (type)
            {
                case NotificationType.PluginStartup:
                case NotificationType.TrackChanged:
                case NotificationType.PlayStateChanged:
                    SafeUpdate();
                    break;
                case NotificationType.NowPlayingArtworkReady:
                    // Artwork (e.g. downloaded from the web) became available after the track started.
                    lock (_updateLock) _artworkTrackUrl = null;
                    SafeUpdate();
                    break;
                case NotificationType.TagsChanged:
                    if (!string.IsNullOrEmpty(sourceFileUrl) && sourceFileUrl == _mbApiInterface.NowPlaying_GetFileUrl())
                    {
                        lock (_updateLock) _artworkTrackUrl = null;
                        SafeUpdate();
                    }
                    break;
            }
        }

        public Dictionary<string, string> GenerateMetaDataDictionary()
        {
            var ret = new Dictionary<string, string>(Enum.GetNames(typeof(MetaDataType)).Length + 8);

            foreach (MetaDataType elem in Enum.GetValues(typeof(MetaDataType)))
            {
                // Artwork is binary data, never useful in a text field.
                if (elem == MetaDataType.Artwork) continue;
                ret[elem.ToString()] = _mbApiInterface.NowPlaying_GetFileTag(elem);
            }
            ret["PlayState"] = _mbApiInterface.Player_GetPlayState().ToString();
            ret["Volume"] = Convert.ToInt32(_mbApiInterface.Player_GetVolume() * 100.0f).ToString();
            ret["Codec"] = _mbApiInterface.NowPlaying_GetFileProperty(FilePropertyType.Kind);
            ret["FileSize"] = _mbApiInterface.NowPlaying_GetFileProperty(FilePropertyType.Size);
            ret["AudioChannels"] = _mbApiInterface.NowPlaying_GetFileProperty(FilePropertyType.Channels);
            ret["AudioSampleRate"] = _mbApiInterface.NowPlaying_GetFileProperty(FilePropertyType.SampleRate);
            ret["AudioBitrate"] = _mbApiInterface.NowPlaying_GetFileProperty(FilePropertyType.Bitrate);
            ret["Duration"] = _mbApiInterface.NowPlaying_GetFileProperty(FilePropertyType.Duration);

            return ret;
        }

        /// <summary>Never let an exception escape into MusicBee.</summary>
        private void SafeUpdate()
        {
            try
            {
                UpdateDiscordPresence(_mbApiInterface.Player_GetPlayState());
            }
            catch (Exception e)
            {
                Debug.WriteLine("DiscordBee: presence update failed: " + e);
            }
        }

        private void UpdateDiscordPresence(PlayState playState)
        {
            lock (_updateLock)
            {
                Debug.WriteLine("DiscordBee: Updating Presence with PlayState {0}...", playState);
                _lastPlayState = playState;

                if (!_settings.UpdatePresenceWhenStopped && (playState == PlayState.Paused || playState == PlayState.Stopped))
                {
                    Debug.WriteLine("Clearing Presence...", "DiscordBee");
                    _sentTrackStartUtc = null;
                    _rpcClient.Close();
                    return;
                }

                var metadata = GenerateMetaDataDictionary();
                string Render(string layout) => _layoutHandler.Render(layout, metadata, _settings.Seperator);

                _rpcClient.SetActivityType(_settings.ActivityType);
                _rpcClient.SetStatusDisplay(_settings.StatusDisplay);
                _rpcClient.SetDetails(Render(_settings.PresenceDetails));
                _rpcClient.SetState(Render(_settings.PresenceState));

                UpdateTimestamps(playState);

                switch (playState)
                {
                    case PlayState.Playing:
                        SetImages(_settings.PlayingImage, Render, metadata);
                        break;
                    case PlayState.Stopped:
                        SetImages(_settings.StoppedImage, Render, metadata);
                        break;
                    case PlayState.Paused:
                        SetImages(_settings.PausedImage, Render, metadata);
                        break;
                    case PlayState.Undefined:
                    case PlayState.Loading:
                        break;
                }

                int.TryParse(Render(_settings.PresenceTrackCnt), out var trackcnt);
                int.TryParse(Render(_settings.PresenceTrackNo), out var trackno);
                metadata.TryGetValue("Album", out var album);
                _rpcClient.SetButtons(
                    RenderButton(_settings.Button1Enabled, _settings.Button1Label, _settings.Button1Url, Render, metadata),
                    RenderButton(_settings.Button2Enabled, _settings.Button2Label, _settings.Button2Url, Render, metadata));

                _rpcClient.SetTrackNumbers(trackno, trackcnt, string.IsNullOrEmpty(album) ? null : "album-" + ImgbbUploader.ComputeHash(System.Text.Encoding.UTF8.GetBytes(album)));

                _rpcClient.UpdatePresence();
            }
        }

        private (string label, string url) RenderButton(bool enabled, string label, string urlTemplate,
            Func<string, string> render, Dictionary<string, string> metadata)
        {
            if (!enabled) return (null, null);
            return (render(label), _layoutHandler.RenderUrl(urlTemplate, metadata));
        }

        private void UpdateTimestamps(PlayState playState)
        {
            if (playState != PlayState.Playing)
            {
                _sentTrackStartUtc = null;
                _rpcClient.ClearTime();
                return;
            }

            var now = DateTime.UtcNow;
            var position = TimeSpan.FromMilliseconds(Math.Max(0, _mbApiInterface.Player_GetPosition()));
            var durationMs = _mbApiInterface.NowPlaying_GetDuration();
            var start = now - position;
            DateTime? end = durationMs > 0 ? start + TimeSpan.FromMilliseconds(durationMs) : (DateTime?)null;

            _sentTrackStartUtc = start;

            if (_settings.ShowRemainingTime && end.HasValue)
            {
                // "xx:xx left"
                _rpcClient.SetTimestamps(null, end);
            }
            else if (_settings.ActivityType == 2 && end.HasValue)
            {
                // Listening: start + end gives a Spotify-like progress bar.
                _rpcClient.SetTimestamps(start, end);
            }
            else
            {
                // "xx:xx elapsed"
                _rpcClient.SetTimestamps(start, null);
            }
        }

        private void CheckForSeek()
        {
            try
            {
                DateTime? sentStart;
                lock (_updateLock)
                {
                    sentStart = _sentTrackStartUtc;
                    if (_lastPlayState != PlayState.Playing || sentStart == null || !_rpcClient.IsConnected) return;
                }

                if (_mbApiInterface.Player_GetPlayState() != PlayState.Playing) return;
                var actualStart = DateTime.UtcNow - TimeSpan.FromMilliseconds(_mbApiInterface.Player_GetPosition());
                if (Math.Abs((actualStart - sentStart.Value).TotalSeconds) > 3)
                {
                    SafeUpdate();
                }
            }
            catch (Exception e)
            {
                Debug.WriteLine("DiscordBee: seek check failed: " + e.Message);
            }
        }

        #region Images
        private void SetImages(string smallImageKey, Func<string, string> render, Dictionary<string, string> metadata)
        {
            if (_settings.TextOnly)
            {
                _rpcClient.ClearAssets();
                return;
            }

            var largeImageText = _settings.ShowFileInformation
                ? render("[Codec] / [AudioBitrate] / [AudioSampleRate] / [AudioChannels] / [FileSize] / [Duration]")
                : render(_settings.LargeImageText);

            var largeImageKey = GetAlbumArtUrl(metadata) ?? render(_settings.LargeImageId);

            _rpcClient.SetLargeAssets(largeImageKey, largeImageText);

            if (_settings.ShowPlayStateIcon)
            {
                _rpcClient.SetSmallAssets(smallImageKey, render(_settings.SmallImageText));
            }
            else
            {
                _rpcClient.SetSmallAssets(null, null);
            }
        }

        /// <summary>
        /// Returns the imgbb URL of the current cover if already uploaded. Otherwise starts the upload
        /// in the background and returns null (the default image is shown until the upload finishes).
        /// </summary>
        private string GetAlbumArtUrl(Dictionary<string, string> metadata)
        {
            if (!_settings.ImgbbEnabled || string.IsNullOrWhiteSpace(_settings.ImgbbApiKey)) return null;

            LoadArtworkForCurrentTrack();
            if (_artworkData == null) return null;

            var cached = _imgbb.GetCachedUrl(_artworkHash);
            if (cached != null) return cached;

            metadata.TryGetValue("Album", out var album);
            metadata.TryGetValue("AlbumArtist", out var albumArtist);
            var name = string.IsNullOrEmpty(album) ? null : (string.IsNullOrEmpty(albumArtist) ? album : albumArtist + " - " + album);
            var hash = _artworkHash;

            _imgbb.UploadAsync(_artworkData, hash, _settings.ImgbbApiKey, name).ContinueWith(t =>
            {
                // Refresh the presence only if this cover still belongs to the playing track.
                if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && t.Result != null && hash == _artworkHash)
                {
                    SafeUpdate();
                }
            });

            return null;
        }

        private void LoadArtworkForCurrentTrack()
        {
            var trackUrl = _mbApiInterface.NowPlaying_GetFileUrl();
            // Already loaded (or known to have no artwork) for this track.
            if (trackUrl == _artworkTrackUrl) return;

            _artworkTrackUrl = trackUrl;
            _artworkData = null;
            _artworkHash = null;

            try
            {
                var base64 = _mbApiInterface.NowPlaying_GetArtwork();
                if (string.IsNullOrEmpty(base64))
                {
                    base64 = _mbApiInterface.NowPlaying_GetDownloadedArtwork();
                }

                if (string.IsNullOrEmpty(base64)) return;

                _artworkData = Convert.FromBase64String(base64);
                _artworkHash = ImgbbUploader.ComputeHash(_artworkData);
            }
            catch (Exception e) when (e is FormatException || e is ArgumentException)
            {
                Debug.WriteLine("DiscordBee: could not read artwork: " + e.Message);
                _artworkData = null;
                _artworkHash = null;
            }
        }
        #endregion
    }
}
