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
            const int extraHeight = 150;
            var newSize = new Size(Size.Width, Size.Height + extraHeight);
            // Order matters: raising MinimumSize above MaximumSize would also push MaximumSize up.
            MaximumSize = newSize;
            MinimumSize = newSize;
            Size = newSize;

            var panel = splitContainer2.Panel1;

            // --- Discord activity -------------------------------------------------------------
            var activityGroup = new GroupBox
            {
                Text = "Discord activity",
                Location = new Point(8, 303),
                Size = new Size(236, 140)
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

            activityGroup.Controls.Add(new Label
            {
                Text = "Details = 1st line, State = 2nd line,\r\nLarge Image Text = 3rd line.",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Location = new Point(6, 106)
            });

            // --- imgbb ----------------------------------------------------------------------
            var imgbbGroup = new GroupBox
            {
                Text = "Album cover (imgbb)",
                Location = new Point(256, 303),
                Size = new Size(236, 140)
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
                Location = new Point(6, 110),
                Size = new Size(224, 26),
                ForeColor = SystemColors.GrayText
            };
            imgbbGroup.Controls.Add(labelImgbbStatus);

            panel.Controls.Add(activityGroup);
            panel.Controls.Add(imgbbGroup);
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
