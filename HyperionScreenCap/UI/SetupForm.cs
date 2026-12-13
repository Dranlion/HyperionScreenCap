using HyperionScreenCap.Capture;
using HyperionScreenCap.Config;
using HyperionScreenCap.Helper;
using HyperionScreenCap.Model;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HyperionScreenCap
{
    /// <summary>
    /// Main settings window: captured screens with live status, general options, remote control and about.
    /// </summary>
    internal class SetupForm : Form
    {
        private readonly MainForm _mainForm;
        private readonly AppSettings _working;
        private bool _dirty;
        private bool _loading = true;

        private readonly Panel _content;
        private readonly FlowLayoutPanel _navigation;
        private readonly Dictionary<Button, Panel> _pages = new Dictionary<Button, Panel>();
        private Button _selectedNavigation;

        private readonly Label _statusDot;
        private readonly Label _statusText;
        private readonly Button _toggleCapture;
        private readonly Label _footerText;
        private readonly Timer _refreshTimer;

        // Screens page
        private FlowLayoutPanel _cards;
        private Label _emptyState;

        // General page
        private CheckBox _captureOnStartup;
        private CheckBox _startWithWindows;
        private CheckBox _checkUpdates;
        private CheckBox _pauseOnUserSwitch;
        private CheckBox _pauseOnSuspend;
        private ComboBox _notifications;
        private ComboBox _theme;
        private Label _themeHint;

        // Remote control page
        private CheckBox _apiEnabled;
        private NumericUpDown _apiPort;
        private CheckBox _apiExcludedTimes;
        private DateTimePicker _apiExcludeStart;
        private DateTimePicker _apiExcludeEnd;
        private TextBox _apiExamples;

        private class Choice<T>
        {
            public T Value;
            public string Text;
            public override string ToString() => Text;
        }

        public SetupForm(MainForm mainForm)
        {
            _mainForm = mainForm;
            _working = SettingsManager.Settings.DeepCopy();

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Hyperion Screen Capture";
            Icon = AppResources.HyperionEnabled;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1000, 680);
            MinimumSize = new Size(860, 560);
            BackColor = Theme.WindowBackground;
            ForeColor = Theme.Text;
            Font = Theme.BodyFont;

            // Header
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 76,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(24, 14, 24, 8),
                BackColor = Theme.WindowBackground
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            titles.Controls.Add(Theme.Label("Hyperion Screen Capture", Theme.TitleFont));
            titles.Controls.Add(Theme.Label($"Version {UpdateChecker.CurrentVersionText}  ·  ambilight for Hyperion", Theme.SmallFont, Theme.MutedText));
            var status = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 6, 0, 0) };
            _statusDot = Theme.Label("●", Theme.HeadingFont, Theme.MutedText);
            _statusDot.Margin = new Padding(0, 3, 4, 0);
            _statusText = Theme.Label("Stopped", Theme.BodyBoldFont);
            _statusText.Margin = new Padding(0, 6, 16, 0);
            _toggleCapture = Theme.PrimaryButton("Start capture");
            _toggleCapture.Margin = new Padding(0);
            _toggleCapture.Click += ToggleCapture_Click;
            status.Controls.AddRange(new Control[] { _statusDot, _statusText, _toggleCapture });
            header.Controls.Add(titles, 0, 0);
            header.Controls.Add(status, 1, 0);

            // Footer
            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 60,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(24, 14, 24, 12),
                BackColor = Theme.WindowBackground
            };
            footer.Paint += (sender, e) =>
            {
                using ( var pen = new Pen(Theme.Border) )
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            Button close = Theme.SecondaryButton("Close");
            close.Margin = new Padding(0);
            close.Click += (sender, e) => Close();
            Button save = Theme.PrimaryButton("Save");
            save.Click += (sender, e) => SaveSettings();
            _footerText = Theme.Label("", Theme.BodyFont, Theme.MutedText);
            _footerText.Margin = new Padding(0, 6, 16, 0);
            footer.Controls.AddRange(new Control[] { close, save, _footerText });

            // Navigation
            var navigationPanel = new Panel { Dock = DockStyle.Left, Width = 200, BackColor = Theme.NavigationBackground, Padding = new Padding(8, 12, 8, 8) };
            _navigation = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.NavigationBackground };
            navigationPanel.Controls.Add(_navigation);

            _content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.WindowBackground };

            Controls.Add(_content);
            Controls.Add(navigationPanel);
            Controls.Add(footer);
            Controls.Add(header);

            Button screens = AddPage("Screens", BuildScreensPage());
            AddPage("General", BuildGeneralPage());
            AddPage("Remote control", BuildRemotePage());
            AddPage("About", BuildAboutPage());
            ShowPage(screens);

            ResumeLayout(false);
            PerformLayout();

            _loading = false;
            UpdateFooter();

            _refreshTimer = new Timer { Interval = AppConstants.UI_REFRESH_INTERVAL_MILLIS };
            _refreshTimer.Tick += (sender, e) => RefreshStatus();
            _refreshTimer.Start();
            RefreshStatus();

            FormClosing += SetupForm_FormClosing;
            FormClosed += (sender, e) => _refreshTimer.Stop();
        }

        #region Pages and navigation

        private Button AddPage(string title, Panel page)
        {
            var button = new Button
            {
                Text = "   " + title,
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                Size = new Size(184, 38),
                Margin = new Padding(0, 0, 0, 4),
                BackColor = Theme.NavigationBackground,
                ForeColor = Theme.Text,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Theme.NavigationSelected;
            button.Click += (sender, e) => ShowPage(button);
            button.Paint += (sender, e) =>
            {
                if ( button != _selectedNavigation )
                    return;
                int barHeight = button.Height / 2;
                using ( var brush = new SolidBrush(Theme.Accent) )
                    e.Graphics.FillRectangle(brush, 0, (button.Height - barHeight) / 2, Theme.Scale(button, 3), barHeight);
            };
            _navigation.Controls.Add(button);

            page.Dock = DockStyle.Fill;
            page.Visible = false;
            _content.Controls.Add(page);
            _pages[button] = page;
            return button;
        }

        private void ShowPage(Button navigation)
        {
            _selectedNavigation = navigation;
            foreach ( KeyValuePair<Button, Panel> entry in _pages )
            {
                bool selected = entry.Key == navigation;
                entry.Value.Visible = selected;
                entry.Key.BackColor = selected ? Theme.NavigationSelected : Theme.NavigationBackground;
                entry.Key.Font = selected ? Theme.BodyBoldFont : Theme.BodyFont;
                entry.Key.Invalidate();
            }
        }

        /// <summary>
        /// Scrollable page whose blocks take the whole width.
        /// </summary>
        private static Panel NewPage(out FlowLayoutPanel stack)
        {
            var page = new Panel { AutoScroll = true, BackColor = Theme.WindowBackground, Padding = new Padding(24, 16, 24, 16) };
            var content = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Location = new Point(24, 16),
                BackColor = Theme.WindowBackground,
                Margin = new Padding(0)
            };
            page.Controls.Add(content);
            page.ClientSizeChanged += (sender, e) => FitWidth(page, content);
            content.ControlAdded += (sender, e) => FitWidth(page, content);
            stack = content;
            return page;
        }

        private static void FitWidth(Panel page, FlowLayoutPanel content)
        {
            int width = page.ClientSize.Width - content.Left - page.Padding.Right;
            if ( width <= 0 )
                return;
            foreach ( Control control in content.Controls )
            {
                if ( control is FlowLayoutPanel nested && nested.FlowDirection == FlowDirection.TopDown )
                {
                    foreach ( Control child in nested.Controls )
                        child.Width = width;
                }
                else
                {
                    control.MinimumSize = new Size(width, 0);
                    control.Width = width;
                }
            }
        }

        private void MarkDirty()
        {
            if ( _loading )
                return;
            _dirty = true;
            UpdateFooter();
        }

        private void UpdateFooter(string message = null)
        {
            if ( message != null )
            {
                _footerText.Text = message;
                _footerText.ForeColor = Theme.Success;
            }
            else
            {
                _footerText.Text = _dirty ? "Unsaved changes" : "";
                _footerText.ForeColor = Theme.Warning;
            }
        }

        #endregion

        #region Screens

        private Panel BuildScreensPage()
        {
            Panel page = NewPage(out FlowLayoutPanel stack);

            var top = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, BackColor = Theme.WindowBackground, Margin = new Padding(0, 0, 0, 12) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            titles.Controls.Add(Theme.Label("Screens", Theme.HeadingFont));
            titles.Controls.Add(Theme.Hint("Each screen with LEDs behind it is captured and sent to its Hyperion server(s). Changes are applied when you save."));
            Button add = Theme.PrimaryButton("+ Add screen");
            add.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            add.Margin = new Padding(0, 4, 0, 0);
            add.Click += (sender, e) => AddScreen();
            top.Controls.Add(titles, 0, 0);
            top.Controls.Add(add, 1, 0);
            stack.Controls.Add(top);

            _emptyState = Theme.Label("No screen yet. Click \"Add screen\", choose the monitor and enter the address of your Hyperion server.",
                Theme.BodyFont, Theme.MutedText);
            _emptyState.Margin = new Padding(0, 24, 0, 0);
            stack.Controls.Add(_emptyState);

            _cards = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.WindowBackground,
                Margin = new Padding(0)
            };
            stack.Controls.Add(_cards);
            BuildCards();
            return page;
        }

        private void BuildCards()
        {
            _cards.SuspendLayout();
            foreach ( Control control in _cards.Controls.Cast<Control>().ToList() )
            {
                _cards.Controls.Remove(control);
                control.Dispose();
            }
            int width = _cards.Parent != null ? _cards.Parent.Width : 0;
            foreach ( HyperionTaskConfiguration configuration in _working.HyperionTaskConfigurations )
            {
                var card = new TaskCard(configuration);
                card.EditRequested += (sender, e) => EditScreen(card);
                card.DeleteRequested += (sender, e) => DeleteScreen(card);
                card.EnabledToggled += (sender, e) => MarkDirty();
                if ( width > 0 )
                    card.Width = width;
                _cards.Controls.Add(card);
            }
            _cards.ResumeLayout();
            _emptyState.Visible = _working.HyperionTaskConfigurations.Count == 0;
            if ( _cards.Parent?.Parent is Panel page && _cards.Parent is FlowLayoutPanel stack )
                FitWidth(page, stack);
            RefreshStatus();
        }

        private HyperionTask FindRunningTask(string id)
        {
            return _mainForm.GetHyperionTasksSnapshot().FirstOrDefault(task => task.Id == id && task.CaptureEnabled);
        }

        private void AddScreen()
        {
            HyperionTaskConfiguration configuration = HyperionTaskConfiguration.BuildUsingDefaultSettings();
            // Prefill with the servers of the other screens: they usually go to the same Hyperion
            HyperionServer existing = _working.HyperionTaskConfigurations.SelectMany(task => task.HyperionServers).FirstOrDefault();
            if ( existing != null )
                configuration.HyperionServers = new List<HyperionServer> { existing.DeepCopy() };

            using ( var form = new CaptureEditForm(configuration, () => null, true) )
            {
                if ( form.ShowDialog(this) != DialogResult.OK )
                    return;
            }
            _working.HyperionTaskConfigurations.Add(configuration);
            MarkDirty();
            BuildCards();
        }

        private void EditScreen(TaskCard card)
        {
            HyperionTaskConfiguration copy = card.Configuration.DeepCopy();
            string id = card.Configuration.Id;
            using ( var form = new CaptureEditForm(copy, () => FindRunningTask(id), false) )
            {
                if ( form.ShowDialog(this) != DialogResult.OK )
                    return;
            }
            int index = _working.HyperionTaskConfigurations.IndexOf(card.Configuration);
            if ( index >= 0 )
                _working.HyperionTaskConfigurations[index] = copy;
            MarkDirty();
            BuildCards();
        }

        private void DeleteScreen(TaskCard card)
        {
            string name = card.Configuration.Dx11MonitorName ?? "this screen";
            if ( MessageBox.Show(this, $"Remove the capture of {name}?", "Remove screen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes )
                return;
            _working.HyperionTaskConfigurations.Remove(card.Configuration);
            MarkDirty();
            BuildCards();
        }

        #endregion

        #region General

        private Panel BuildGeneralPage()
        {
            Panel page = NewPage(out FlowLayoutPanel stack);

            CardPanel startup = Theme.Section("Startup");
            _captureOnStartup = Theme.CheckBox("Start the capture when the application starts", _working.CaptureOnStartup);
            _startWithWindows = Theme.CheckBox("Start the application with Windows", StartupManager.IsEnabled);
            _checkUpdates = Theme.CheckBox("Check for updates at startup", _working.CheckUpdateOnStartup);
            startup.Content.Controls.AddRange(new Control[] { _captureOnStartup, _startWithWindows, _checkUpdates });

            CardPanel pause = Theme.Section("Pause", "The LEDs go back to their other sources (or turn off) while the capture is paused.");
            _pauseOnUserSwitch = Theme.CheckBox("Pause while the session is locked or another user is active", _working.PauseOnUserSwitch);
            _pauseOnSuspend = Theme.CheckBox("Pause while the computer sleeps or the screens are turned off", _working.PauseOnSystemSuspend);
            pause.Content.Controls.AddRange(new Control[] { _pauseOnUserSwitch, _pauseOnSuspend });

            CardPanel appearance = Theme.Section("Appearance and notifications");
            _theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
            AddChoices(_theme, _working.Theme,
                (AppTheme.System, "Same as Windows"), (AppTheme.Light, "Light"), (AppTheme.Dark, "Dark"));
            appearance.Content.Controls.Add(Field("Theme", _theme));
            _themeHint = Theme.Hint("");
            appearance.Content.Controls.Add(_themeHint);
            _notifications = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
            AddChoices(_notifications, _working.NotificationLevel,
                (NotificationLevel.None, "None"), (NotificationLevel.Error, "Errors only"), (NotificationLevel.Info, "Everything"));
            appearance.Content.Controls.Add(Field("Notifications", _notifications));

            CardPanel troubleshooting = Theme.Section("Troubleshooting", "The log describes every capture, connection and error. Include it when you report a problem.");
            Button logs = Theme.SecondaryButton("Open the logs folder");
            logs.Click += (sender, e) => MiscUtils.OpenFolder(MiscUtils.GetLogDirectory());
            Button monitors = Theme.SecondaryButton("Detected monitors");
            monitors.Click += (sender, e) => ShowMonitors();
            Button updates = Theme.SecondaryButton("Check for updates");
            updates.Click += (sender, e) => UpdateChecker.StartUpdateCheck(false, this);
            troubleshooting.Content.Controls.Add(Row(logs, monitors, updates));

            stack.Controls.AddRange(new Control[] { startup, pause, appearance, troubleshooting });

            foreach ( CheckBox checkBox in new[] { _captureOnStartup, _startWithWindows, _checkUpdates, _pauseOnUserSwitch, _pauseOnSuspend } )
                checkBox.CheckedChanged += (sender, e) => MarkDirty();
            _notifications.SelectedIndexChanged += (sender, e) => MarkDirty();
            _theme.SelectedIndexChanged += (sender, e) =>
            {
                MarkDirty();
                _themeHint.Text = GetChoice<AppTheme>(_theme) != SettingsManager.Settings.Theme ? "The new theme is applied after restarting the application." : "";
            };
            return page;
        }

        private static void AddChoices<T>(ComboBox comboBox, T selected, params (T value, string text)[] choices)
        {
            foreach ( (T value, string text) in choices )
            {
                var choice = new Choice<T> { Value = value, Text = text };
                comboBox.Items.Add(choice);
                if ( Equals(value, selected) )
                    comboBox.SelectedItem = choice;
            }
            if ( comboBox.SelectedIndex < 0 )
                comboBox.SelectedIndex = 0;
        }

        private static T GetChoice<T>(ComboBox comboBox)
        {
            return ((Choice<T>) comboBox.SelectedItem).Value;
        }

        private static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                BackColor = Theme.CardBackground,
                Margin = new Padding(0, 6, 0, 2)
            };
            row.Controls.AddRange(controls);
            return row;
        }

        private static FlowLayoutPanel Field(string label, Control control)
        {
            Label text = Theme.Label(label);
            text.AutoSize = false;
            text.Size = new Size(140, 24);
            text.TextAlign = ContentAlignment.MiddleLeft;
            text.Margin = new Padding(0, 2, 8, 0);
            control.Margin = new Padding(0, 2, 8, 0);
            return Row(text, control);
        }

        private void ShowMonitors()
        {
            string text;
            try
            {
                text = DX11ScreenCapture.GetAvailableMonitors();
            }
            catch ( Exception ex )
            {
                text = $"Unable to list the monitors: {ex.Message}";
            }
            MessageBox.Show(this, text, "Detected monitors", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        #endregion

        #region Remote control

        private Panel BuildRemotePage()
        {
            Panel page = NewPage(out FlowLayoutPanel stack);

            CardPanel api = Theme.Section("HTTP API", "Lets home automation (Home Assistant, Jeedom, a script…) start and stop the capture.");
            _apiEnabled = Theme.CheckBox("Enable the API", _working.ApiEnabled);
            api.Content.Controls.Add(_apiEnabled);
            _apiPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = _working.ApiPort, Width = 90 };
            api.Content.Controls.Add(Field("Port", _apiPort));
            api.Content.Controls.Add(Theme.Hint("The first time, Windows asks for administrator rights once, to allow the application to listen on this port."));

            CardPanel excluded = Theme.Section("Quiet hours", "ON and OFF commands are ignored during this time range, unless they include force=true.");
            _apiExcludedTimes = Theme.CheckBox("Ignore commands during quiet hours", _working.ApiExcludedTimesEnabled);
            excluded.Content.Controls.Add(_apiExcludedTimes);
            _apiExcludeStart = TimePicker(_working.ApiExcludeTimeStart);
            _apiExcludeEnd = TimePicker(_working.ApiExcludeTimeEnd);
            Label to = Theme.Label("to");
            to.Margin = new Padding(0, 6, 8, 0);
            Label from = Theme.Label("From");
            from.AutoSize = false;
            from.Size = new Size(140, 24);
            from.TextAlign = ContentAlignment.MiddleLeft;
            from.Margin = new Padding(0, 2, 8, 0);
            excluded.Content.Controls.Add(Row(from, _apiExcludeStart, to, _apiExcludeEnd));

            CardPanel usage = Theme.Section("Usage");
            _apiExamples = new TextBox
            {
                ReadOnly = true,
                Multiline = true,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.CardBackground,
                ForeColor = Theme.Text,
                Font = new Font("Consolas", 9.5f),
                Width = 600,
                Height = 90,
                Margin = new Padding(0, 4, 0, 0)
            };
            usage.Content.Controls.Add(_apiExamples);
            UpdateApiExamples();

            stack.Controls.AddRange(new Control[] { api, excluded, usage });

            _apiEnabled.CheckedChanged += (sender, e) => MarkDirty();
            _apiExcludedTimes.CheckedChanged += (sender, e) => MarkDirty();
            _apiPort.ValueChanged += (sender, e) => { MarkDirty(); UpdateApiExamples(); };
            _apiExcludeStart.ValueChanged += (sender, e) => MarkDirty();
            _apiExcludeEnd.ValueChanged += (sender, e) => MarkDirty();
            return page;
        }

        private static DateTimePicker TimePicker(TimeSpan time)
        {
            return new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "HH:mm",
                ShowUpDown = true,
                Width = 80,
                Value = DateTime.Today.Add(time),
                Margin = new Padding(0, 2, 8, 0)
            };
        }

        private void UpdateApiExamples()
        {
            string baseUrl = $"http://{Environment.MachineName.ToLowerInvariant()}:{_apiPort.Value}/API?command=";
            _apiExamples.Text = string.Join(Environment.NewLine,
                baseUrl + "ON",
                baseUrl + "OFF",
                baseUrl + "ON&force=true",
                baseUrl + "STATE      → True / False");
        }

        #endregion

        #region About

        private Panel BuildAboutPage()
        {
            Panel page = NewPage(out FlowLayoutPanel stack);

            CardPanel about = Theme.Section("Hyperion Screen Capture", $"Version {UpdateChecker.CurrentVersionText}");
            about.Content.Controls.Add(Theme.Hint("Captures your screens with the DirectX 11 desktop duplication API and sends a small image to Hyperion.ng or Hyperion, so the LEDs behind each screen follow what is displayed."));
            about.Content.Controls.Add(Link("Project page and releases", UpdateChecker.REPOSITORY_URL));
            about.Content.Controls.Add(Link("Report a problem", UpdateChecker.REPOSITORY_URL + "/issues"));

            CardPanel credits = Theme.Section("Credits");
            credits.Content.Controls.Add(Theme.Hint("Fork maintained by Dranlion. Based on HyperionScreenCap by @sabaatworld and hanselb, under the MIT license."));
            credits.Content.Controls.Add(Link("Original project", "https://github.com/sabaatworld/HyperionScreenCap"));
            credits.Content.Controls.Add(Link("Hyperion.ng", "https://github.com/hyperion-project/hyperion.ng"));

            stack.Controls.AddRange(new Control[] { about, credits });
            return page;
        }

        private static LinkLabel Link(string text, string url)
        {
            var link = new LinkLabel
            {
                Text = text,
                AutoSize = true,
                LinkColor = Theme.Accent,
                ActiveLinkColor = Theme.Accent,
                VisitedLinkColor = Theme.Accent,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 6, 0, 0)
            };
            link.LinkClicked += (sender, e) => MiscUtils.OpenUrl(url);
            return link;
        }

        #endregion

        #region Status, save and close

        private void RefreshStatus()
        {
            bool running = _mainForm.CaptureEnabled;
            List<HyperionTask> tasks = _mainForm.GetHyperionTasksSnapshot();

            if ( running )
            {
                int capturing = tasks.Count(task => task.State == HyperionTask.TaskState.Capturing);
                _statusText.Text = capturing == tasks.Count
                    ? $"Capturing {capturing} screen{(capturing > 1 ? "s" : "")}"
                    : $"Capturing {capturing} of {tasks.Count} screens";
                _statusDot.ForeColor = capturing == tasks.Count ? Theme.Success : Theme.Warning;
                _toggleCapture.Text = "Stop capture";
            }
            else
            {
                _statusText.Text = "Stopped";
                _statusDot.ForeColor = Theme.MutedText;
                _toggleCapture.Text = "Start capture";
            }

            // Only while the screens page is displayed: the previews cost a copy of each frame
            if ( _cards == null || _cards.Parent?.Parent?.Visible != true )
                return;
            foreach ( TaskCard card in _cards.Controls.OfType<TaskCard>() )
            {
                HyperionTask task = running ? tasks.FirstOrDefault(candidate => candidate.Id == card.Configuration.Id && candidate.CaptureEnabled) : null;
                card.UpdateStatus(task, running);
            }
        }

        private void ToggleCapture_Click(object sender, EventArgs e)
        {
            if ( !_mainForm.CaptureEnabled && _dirty )
            {
                DialogResult answer = MessageBox.Show(this, "Save your changes before starting the capture?", "Hyperion Screen Capture",
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if ( answer == DialogResult.Cancel )
                    return;
                if ( answer == DialogResult.Yes )
                {
                    SaveSettings(startCapture: true);
                    return;
                }
            }
            _mainForm.ToggleCapture(_mainForm.CaptureEnabled ? MainForm.CaptureCommand.OFF : MainForm.CaptureCommand.ON);
        }

        private void ReadControls()
        {
            _working.CaptureOnStartup = _captureOnStartup.Checked;
            _working.CheckUpdateOnStartup = _checkUpdates.Checked;
            _working.PauseOnUserSwitch = _pauseOnUserSwitch.Checked;
            _working.PauseOnSystemSuspend = _pauseOnSuspend.Checked;
            _working.NotificationLevel = GetChoice<NotificationLevel>(_notifications);
            _working.Theme = GetChoice<AppTheme>(_theme);
            _working.ApiEnabled = _apiEnabled.Checked;
            _working.ApiPort = (int) _apiPort.Value;
            _working.ApiExcludedTimesEnabled = _apiExcludedTimes.Checked;
            _working.ApiExcludeTimeStart = _apiExcludeStart.Value.TimeOfDay;
            _working.ApiExcludeTimeEnd = _apiExcludeEnd.Value.TimeOfDay;
        }

        private bool SaveSettings(bool startCapture = false)
        {
            try
            {
                ReadControls();
                if ( _startWithWindows.Checked != StartupManager.IsEnabled )
                    StartupManager.SetEnabled(_startWithWindows.Checked);
                _mainForm.ApplySettings(_working.DeepCopy(), startCapture);
                _dirty = false;
                UpdateFooter("Saved and applied ✓");
                return true;
            }
            catch ( Exception ex )
            {
                MessageBox.Show(this, $"Unable to save the settings: {ex.Message}", "Hyperion Screen Capture", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private void SetupForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if ( !_dirty || e.CloseReason != CloseReason.UserClosing )
                return;
            DialogResult answer = MessageBox.Show(this, "Save your changes?", "Hyperion Screen Capture", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if ( answer == DialogResult.Cancel || (answer == DialogResult.Yes && !SaveSettings()) )
                e.Cancel = true;
        }

        #endregion
    }
}
