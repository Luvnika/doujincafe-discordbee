using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace MusicBeePlugin
{
    public partial class SettingsWindow : Form
    {
        // Values must match DiscordRPC.ActivityType / StatusDisplayType.
        private static readonly int[] ActivityTypeValues = { 2, 0, 3, 5 };
        private static readonly string[] ActivityTypeNames = { "Listening to", "Playing", "Watching", "Competing in" };
        private static readonly int[] StatusDisplayValues = { 2, 1, 0 };

        private readonly Plugin _parent;
        private PlaceholderTableWindow _placeholderTableWindow;
        private readonly Settings _settings;
        private bool _defaultsRestored;

        private ComboBox comboActivityType;
        private ComboBox comboStatusDisplay;
        private CheckBox checkBoxImgbb;
        private TextBox textBoxImgbbKey;
        private Button buttonImgbbClearCache;
        private Label labelImgbbStatus;
        private CheckBox checkBoxPlayStateIcon;
        private CheckBox checkBoxButton1;
        private TextBox textBoxButton1Label;
        private TextBox textBoxButton1Url;
        private CheckBox checkBoxButton2;
        private TextBox textBoxButton2Label;
        private TextBox textBoxButton2Url;

        public SettingsWindow(Plugin parent, Settings settings)
        {
            _parent = parent;
            _settings = settings;
            InitializeComponent();
            InitializeExtraControls();
            UpdateValues(_settings);
            Text += " (v" + parent.GetVersionString() + ")";

            FormClosing += OnFormClosing;
            Shown += OnShown;
            VisibleChanged += OnVisibleChanged;
        }

        /// <summary>Controls added by this fork (kept out of the designer file to keep the diff small).</summary>
        private void InitializeExtraControls()
        {
            const int extraHeight = 300;
            // Don't grow past the screen on small displays; the options area scrolls instead.
            var workArea = Screen.PrimaryScreen?.WorkingArea.Height ?? 1080;
            var newSize = new Size(Size.Width, Math.Min(Size.Height + extraHeight, workArea));
            // Order matters: raising MinimumSize above MaximumSize would also push MaximumSize up.
            MaximumSize = newSize;
            MinimumSize = newSize;
            Size = newSize;

            var panel = splitContainer2.Panel1;
            panel.AutoScroll = true;

            // --- Discord activity -------------------------------------------------------------
            var activityGroup = new GroupBox
            {
                Text = "Discord activity",
                Location = new Point(8, 303),
                Size = new Size(236, 162)
            };

            activityGroup.Controls.Add(new Label { Text = "Activity type:", AutoSize = true, Location = new Point(6, 20) });
            comboActivityType = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(9, 36),
                Size = new Size(215, 21)
            };
            comboActivityType.Items.AddRange(new object[]
            {
                "Listening (\"Listening to MusicBee\")",
                "Playing (\"Playing MusicBee\")",
                "Watching",
                "Competing"
            });
            comboActivityType.SelectedIndexChanged += (s, e) => UpdatePreviewHeader();
            activityGroup.Controls.Add(comboActivityType);

            activityGroup.Controls.Add(new Label { Text = "Status in member list shows:", AutoSize = true, Location = new Point(6, 64) });
            comboStatusDisplay = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(9, 80),
                Size = new Size(215, 21)
            };
            comboStatusDisplay.Items.AddRange(new object[]
            {
                "Details (song title)",
                "State (artist)",
                "App name (\"MusicBee\")"
            });
            activityGroup.Controls.Add(comboStatusDisplay);

            checkBoxPlayStateIcon = new CheckBox
            {
                Text = "Show play / pause icon",
                AutoSize = true,
                Location = new Point(9, 107)
            };
            activityGroup.Controls.Add(checkBoxPlayStateIcon);

            activityGroup.Controls.Add(new Label
            {
                Text = "Details = 1st line, State = 2nd line,\r\nLarge Image Text = 3rd line.",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Location = new Point(6, 130)
            });

            // --- imgbb ----------------------------------------------------------------------
            var imgbbGroup = new GroupBox
            {
                Text = "Album cover (imgbb)",
                Location = new Point(256, 303),
                Size = new Size(236, 162)
            };

            checkBoxImgbb = new CheckBox
            {
                Text = "Upload album cover to imgbb",
                AutoSize = true,
                Location = new Point(9, 19)
            };
            imgbbGroup.Controls.Add(checkBoxImgbb);

            imgbbGroup.Controls.Add(new Label { Text = "API key:", AutoSize = true, Location = new Point(6, 42) });
            textBoxImgbbKey = new TextBox
            {
                Location = new Point(9, 58),
                Size = new Size(215, 20),
                UseSystemPasswordChar = true
            };
            imgbbGroup.Controls.Add(textBoxImgbbKey);

            var linkGetKey = new LinkLabel
            {
                Text = "Get a free API key",
                AutoSize = true,
                Location = new Point(6, 86)
            };
            linkGetKey.LinkClicked += (s, e) =>
            {
                try { Process.Start("https://api.imgbb.com/"); }
                catch (Exception ex) { Debug.WriteLine("DiscordBee: " + ex.Message); }
            };
            imgbbGroup.Controls.Add(linkGetKey);

            buttonImgbbClearCache = new Button
            {
                Text = "Clear cache",
                Location = new Point(134, 82),
                Size = new Size(90, 23),
                UseVisualStyleBackColor = true
            };
            buttonImgbbClearCache.Click += (s, e) =>
            {
                _parent.Imgbb?.ClearCache();
                UpdateImgbbStatus();
            };
            imgbbGroup.Controls.Add(buttonImgbbClearCache);

            labelImgbbStatus = new Label
            {
                AutoSize = false,
                Location = new Point(6, 112),
                Size = new Size(224, 44),
                ForeColor = SystemColors.GrayText
            };
            imgbbGroup.Controls.Add(labelImgbbStatus);

            // --- Buttons --------------------------------------------------------------------
            var buttonsGroup = new GroupBox
            {
                Text = "Buttons (max. 2)",
                Location = new Point(8, 471),
                Size = new Size(484, 124)
            };

            buttonsGroup.Controls.Add(new Label { Text = "Label", AutoSize = true, Location = new Point(87, 17) });
            buttonsGroup.Controls.Add(new Label { Text = "URL (placeholders allowed)", AutoSize = true, Location = new Point(197, 17) });

            checkBoxButton1 = new CheckBox { Text = "Button 1", AutoSize = true, Location = new Point(9, 36) };
            textBoxButton1Label = new TextBox { Location = new Point(90, 34), Size = new Size(102, 20), MaxLength = 31 };
            textBoxButton1Url = new TextBox { Location = new Point(200, 34), Size = new Size(274, 20), MaxLength = 512 };
            checkBoxButton2 = new CheckBox { Text = "Button 2", AutoSize = true, Location = new Point(9, 62) };
            textBoxButton2Label = new TextBox { Location = new Point(90, 60), Size = new Size(102, 20), MaxLength = 31 };
            textBoxButton2Url = new TextBox { Location = new Point(200, 60), Size = new Size(274, 20), MaxLength = 512 };
            buttonsGroup.Controls.AddRange(new Control[]
            {
                checkBoxButton1, textBoxButton1Label, textBoxButton1Url,
                checkBoxButton2, textBoxButton2Label, textBoxButton2Url
            });

            buttonsGroup.Controls.Add(new Label
            {
                Text = "Placeholders in URLs are encoded, e.g. https://www.last.fm/music/[AlbumArtist]/[Album]\r\n" +
                       "Discord shows activity buttons to other people only, not to yourself.",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Location = new Point(6, 88)
            });

            panel.Controls.Add(activityGroup);
            panel.Controls.Add(imgbbGroup);
            panel.Controls.Add(buttonsGroup);
        }

        private void UpdatePreviewHeader()
        {
            var idx = comboActivityType.SelectedIndex < 0 ? 0 : comboActivityType.SelectedIndex;
            label1.Text = ActivityTypeNames[idx] + " MusicBee";
        }

        private void UpdateImgbbStatus()
        {
            var imgbb = _parent.Imgbb;
            if (imgbb == null)
            {
                labelImgbbStatus.Text = "";
                return;
            }

            labelImgbbStatus.Text = string.IsNullOrEmpty(imgbb.LastError)
                ? $"{imgbb.CacheCount} cover(s) uploaded and cached."
                : "Last error: " + imgbb.LastError;
        }

        private void OnVisibleChanged(object sender, EventArgs eventArgs)
        {
            if (Visible)
            {
                UpdateValues(_settings);
            }
        }

        private void OnShown(object sender, EventArgs eventArgs)
        {
            UpdateValues(_settings);
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason != CloseReason.UserClosing) return;
            Hide();
            e.Cancel = true;
        }

        private void DetectClientIdChanges(object sender, EventArgs e)
        {
            RemindToRestart.Visible = _settings.ClientId != ((TextBox)sender).Text;
        }

        private void UpdateValues(Settings settings)
        {
            textBoxTrackNo.Text = settings.PresenceTrackNo;
            textBoxTrackCnt.Text = settings.PresenceTrackCnt;
            textBoxDetails.Text = settings.PresenceDetails;
            textBoxState.Text = settings.PresenceState;
            textBoxSmallImage.Text = settings.SmallImageText;
            textBoxSeperator.Text = settings.Seperator;
            checkBoxPresenceUpdate.Checked = settings.UpdatePresenceWhenStopped;
            checkBoxShowRemainingTime.Checked = settings.ShowRemainingTime;
            checkBoxTextOnly.Checked = settings.TextOnly;
            clientId.Text = settings.ClientId;
            largeImageId.Text = settings.LargeImageId;
            playingImageId.Text = settings.PlayingImage;
            pausedImageId.Text = settings.PausedImage;
            stoppedImage.Text = settings.StoppedImage;
            displayFileInfoCheckbox.Checked = settings.ShowFileInformation;
            largeImageText.Text = settings.LargeImageText;

            comboActivityType.SelectedIndex = Math.Max(0, Array.IndexOf(ActivityTypeValues, settings.ActivityType));
            comboStatusDisplay.SelectedIndex = Math.Max(0, Array.IndexOf(StatusDisplayValues, settings.StatusDisplay));
            checkBoxImgbb.Checked = settings.ImgbbEnabled;
            textBoxImgbbKey.Text = settings.ImgbbApiKey;
            checkBoxPlayStateIcon.Checked = settings.ShowPlayStateIcon;
            checkBoxButton1.Checked = settings.Button1Enabled;
            textBoxButton1Label.Text = settings.Button1Label;
            textBoxButton1Url.Text = settings.Button1Url;
            checkBoxButton2.Checked = settings.Button2Enabled;
            textBoxButton2Label.Text = settings.Button2Label;
            textBoxButton2Url.Text = settings.Button2Url;
            UpdatePreviewHeader();
            UpdateImgbbStatus();
        }

        private void buttonPlaceholders_Click(object sender, EventArgs e)
        {
            _placeholderTableWindow = new PlaceholderTableWindow();
            _placeholderTableWindow.UpdateTable(_parent.GenerateMetaDataDictionary());
            _placeholderTableWindow.Show(this);
        }

        private void buttonRestoreDefaults_Click(object sender, EventArgs e)
        {
            _settings.Clear();
            UpdateValues(_settings);
            _defaultsRestored = true;
        }

        private void buttonSaveClose_Click(object sender, EventArgs e)
        {
            if (checkBoxImgbb.Checked && string.IsNullOrWhiteSpace(textBoxImgbbKey.Text))
            {
                MessageBox.Show(this,
                    "Enter your imgbb API key to upload album covers (link \"Get a free API key\").",
                    "DiscordBee", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            foreach (var (enabled, url, name) in new[]
                     {
                         (checkBoxButton1.Checked, textBoxButton1Url.Text.Trim(), "Button 1"),
                         (checkBoxButton2.Checked, textBoxButton2Url.Text.Trim(), "Button 2")
                     })
            {
                if (enabled && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                    !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this, name + ": the URL must start with https:// or http://",
                        "DiscordBee", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }

            _settings.PresenceTrackNo = textBoxTrackNo.Text;
            _settings.PresenceTrackCnt = textBoxTrackCnt.Text;
            _settings.PresenceDetails = textBoxDetails.Text;
            _settings.PresenceState = textBoxState.Text;
            _settings.SmallImageText = textBoxSmallImage.Text;
            _settings.Seperator = textBoxSeperator.Text;
            _settings.UpdatePresenceWhenStopped = checkBoxPresenceUpdate.Checked;
            _settings.ShowRemainingTime = checkBoxShowRemainingTime.Checked;
            _settings.TextOnly = checkBoxTextOnly.Checked;
            _settings.ClientId = clientId.Text.Trim();
            _settings.LargeImageId = largeImageId.Text;
            _settings.PlayingImage = playingImageId.Text;
            _settings.PausedImage = pausedImageId.Text;
            _settings.StoppedImage = stoppedImage.Text;
            _settings.ShowFileInformation = displayFileInfoCheckbox.Checked;
            _settings.LargeImageText = largeImageText.Text;
            _settings.ActivityType = ActivityTypeValues[Math.Max(0, comboActivityType.SelectedIndex)];
            _settings.StatusDisplay = StatusDisplayValues[Math.Max(0, comboStatusDisplay.SelectedIndex)];
            _settings.ImgbbEnabled = checkBoxImgbb.Checked;
            _settings.ImgbbApiKey = textBoxImgbbKey.Text.Trim();
            _settings.ShowPlayStateIcon = checkBoxPlayStateIcon.Checked;
            _settings.Button1Enabled = checkBoxButton1.Checked;
            _settings.Button1Label = textBoxButton1Label.Text.Trim();
            _settings.Button1Url = textBoxButton1Url.Text.Trim();
            _settings.Button2Enabled = checkBoxButton2.Checked;
            _settings.Button2Label = textBoxButton2Label.Text.Trim();
            _settings.Button2Url = textBoxButton2Url.Text.Trim();

            if (_defaultsRestored && !_settings.IsDirty)
            {
                _settings.Delete();
                _defaultsRestored = false;
            }

            // Save and apply right away (Client ID included), no MusicBee restart needed.
            _parent.ApplySettings();
            RemindToRestart.Visible = false;
            Hide();
        }
    }
}
