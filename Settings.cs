using System;
using System.IO;
using System.Reflection;
using System.Xml;
using System.Runtime.Serialization;
using System.Linq;

namespace MusicBeePlugin
{
    // Fields are written via reflection (SetIfChanged) and DataContractSerializer.
#pragma warning disable CS0649
    [DataContract]
    public class Settings
    {
        private string FilePath { get; set; }
        public bool IsDirty { get; private set; }

        // Don't serialize properties so only user set changes are serialized and not default values

        #region Settings

        [DataMember] private string _seperator;

        public string Seperator
        {
            get => _seperator ?? "./-_";
            set => SetIfChanged("_seperator", value);
        }

        [DataMember] private string _smallImageText;

        public string SmallImageText
        {
            get => _smallImageText ?? "[Volume]%";
            set => SetIfChanged("_smallImageText", value);
        }

        [DataMember] private string _presenceState;

        // Second line of the activity card (below the song title).
        public string PresenceState
        {
            get => _presenceState ?? "[Artist]";
            set => SetIfChanged("_presenceState", value);
        }

        [DataMember] private string _presenceDetails;

        // First (bold) line of the activity card: the song title.
        public string PresenceDetails
        {
            get => _presenceDetails ?? "[TrackTitle]";
            set => SetIfChanged("_presenceDetails", value);
        }

        [DataMember] private int? _activityType;

        /// <summary>
        /// Discord activity type: 0 = Playing, 2 = Listening, 3 = Watching, 5 = Competing.
        /// "Listening" makes Discord show "Listening to ..." instead of "Playing MusicBee".
        /// </summary>
        public int ActivityType
        {
            get => _activityType ?? 2;
            set => SetIfChanged("_activityType", value);
        }

        [DataMember] private int? _statusDisplay;

        /// <summary>
        /// Which field Discord shows in the member list / short status:
        /// 0 = application name ("MusicBee"), 1 = State (artist), 2 = Details (song title).
        /// </summary>
        public int StatusDisplay
        {
            get => _statusDisplay ?? 2;
            set => SetIfChanged("_statusDisplay", value);
        }

        [DataMember] private string _presenceTrackCnt;

        public string PresenceTrackCnt
        {
            get => _presenceTrackCnt ?? "[TrackCount]";
            set => SetIfChanged("_presenceTrackCnt", value);
        }

        [DataMember] private string _presenceTrackNo;

        public string PresenceTrackNo
        {
            get => _presenceTrackNo ?? "[TrackNo]";
            set => SetIfChanged("_presenceTrackNo", value);
        }

        [DataMember] private bool? _updatePresenceWhenStopped;

        public bool UpdatePresenceWhenStopped
        {
            get => !_updatePresenceWhenStopped.HasValue || _updatePresenceWhenStopped.Value;
            set => SetIfChanged("_updatePresenceWhenStopped", value);
        }

        [DataMember] private bool? _showRemainingTime;

        public bool ShowRemainingTime
        {
            get => _showRemainingTime.HasValue && _showRemainingTime.Value;
            set => SetIfChanged("_showRemainingTime", value);
        }

        [DataMember] private bool? _textOnly;

        public bool TextOnly
        {
            get => _textOnly.HasValue && _textOnly.Value;
            set => SetIfChanged("_textOnly", value);
        }

        [DataMember] private string _largeImageText;

        public string LargeImageText
        {
            get => _largeImageText ?? "[Album]";
            set => SetIfChanged("_largeImageText", value);
        }

        #region imgbb
        [DataMember] private bool? _imgbbEnabled;

        public bool ImgbbEnabled
        {
            get => _imgbbEnabled.HasValue && _imgbbEnabled.Value;
            set => SetIfChanged("_imgbbEnabled", value);
        }

        [DataMember] private string _imgbbApiKey;

        public string ImgbbApiKey
        {
            get => _imgbbApiKey ?? "";
            set => SetIfChanged("_imgbbApiKey", value);
        }
        #endregion

        #region Custom Stuff
        [DataMember] private string _clientId;

        public string ClientId
        {
            get => _clientId ?? "409394531948298250";
            set => SetIfChanged("_clientId", value);
        }

        [DataMember] private string _largeImageId;

        public string LargeImageId
        {
            get => _largeImageId ?? "logo";
            set => SetIfChanged("_largeImageId", value);
        }

        [DataMember] private string _playingImage;

        public string PlayingImage
        {
            get => _playingImage ?? "play";
            set => SetIfChanged("_playingImage", value);
        }

        [DataMember] private string _pausedImage;

        public string PausedImage
        {
            get => _pausedImage ?? "pause";
            set => SetIfChanged("_pausedImage", value);
        }

        [DataMember] private string _stoppedImage;

        public string StoppedImage
        {
            get => _stoppedImage ?? "stop";
            set => SetIfChanged("_stoppedImage", value);
        }

        // Replaces the old inverted "_doNotDisplayInformation" option (which defaulted to showing
        // codec/bitrate info instead of the album). Old settings files still load; the old value is ignored.
        [DataMember] private bool? _showFileInformation;

        public bool ShowFileInformation
        {
            get => _showFileInformation.HasValue && _showFileInformation.Value;
            set => SetIfChanged("_showFileInformation", value);
        }
        #endregion

        #endregion

        public static Settings GetInstance(string filePath)
        {
            Settings newSettings;

            try
            {
                newSettings = Load(filePath);
            }
            catch (Exception e) when (e is IOException || e is XmlException || e is InvalidOperationException ||
                                      e is SerializationException || e is UnauthorizedAccessException)
            {
                newSettings = new Settings();
            }

            if (newSettings == null) newSettings = new Settings();

            newSettings.FilePath = filePath;

            return newSettings;
        }

        private void SetIfChanged<T>(string fieldName, T value)
        {
            var target = GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);

            if (target == null) return;
            var targetProp = GetType().GetProperty(getPropertyNameForField(target.Name), BindingFlags.Instance | BindingFlags.Public);
            if (targetProp == null) return;
            if (targetProp.GetValue(this, null).Equals(value)) return;
            target.SetValue(this, value);
            IsDirty = true;
        }

        private string getPropertyNameForField(string field)
        {
            if (!field.StartsWith("_")) return null;
            var tmp = field.Remove(0, 1);
            return tmp.First().ToString().ToUpper() + tmp.Substring(1);
        }

        public void Save()
        {
            if (!IsDirty) return;
            if (Path.GetDirectoryName(FilePath) != null && !Directory.Exists(Path.GetDirectoryName(FilePath)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? throw new InvalidOperationException());
            }

            using (var writer = XmlWriter.Create(FilePath))
            {
                var serializer = new DataContractSerializer(GetType());
                serializer.WriteObject(writer, this);
                writer.Flush();
            }
        }

        private static Settings Load(string filePath)
        {
            using (var stream = File.OpenRead(filePath))
            {
                var serializer = new DataContractSerializer(typeof(Settings));
                return serializer.ReadObject(stream) as Settings;
            }
        }

        public void Delete()
        {
            if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }

            // Only remove the folder if nothing else (e.g. the imgbb cache) lives in it,
            // Directory.Delete throws on non-empty folders.
            var dir = Path.GetDirectoryName(FilePath);
            if (dir != null && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
            }

            Clear();
        }

        public void Clear()
        {
            var properties = GetType().GetProperties();

            foreach (var propertyInfo in properties)
            {
                if (propertyInfo.PropertyType == typeof(string) && propertyInfo.Name != "FilePath")
                {
                    propertyInfo.SetValue(this, null, null);
                }
            }

            // field is used for boolean settings because nullable is used internally and property would be non-nullable
            var fields = GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance);

            foreach (var fieldInfo in fields)
            {
                if (!fieldInfo.Name.StartsWith("_")) continue;
                if (fieldInfo.FieldType == typeof(bool?) || fieldInfo.FieldType == typeof(int?))
                {
                    fieldInfo.SetValue(this, null);
                }
            }

            IsDirty = false;
        }
    }
}
