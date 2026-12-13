using HyperionScreenCap.Capture;
using HyperionScreenCap.Helper;
using HyperionScreenCap.Model;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HyperionScreenCap
{
    /// <summary>
    /// Edits one captured screen: which monitor, the image sent and the Hyperion servers.
    /// </summary>
    internal class CaptureEditForm : Form
    {
        private static readonly int[] SCALING_FACTORS = { 4, 8, 16, 32, 64, 128 };

        private readonly HyperionTaskConfiguration _configuration;
        private readonly Func<HyperionTask> _runningTask;

        private readonly ComboBox _monitor;
        private readonly Label _monitorHint;
        private readonly PictureBox _preview;
        private readonly Label _previewHint;
        private readonly ComboBox _size;
        private readonly NumericUpDown _maxFps;
        private readonly CheckBox _gpuDownscale;
        private readonly NumericUpDown _timeout;
        private readonly FlowLayoutPanel _serverRows;
        private readonly Label _validation;
        private readonly Timer _previewTimer;
        private readonly FlowLayoutPanel _stack;
        private readonly Panel _scroll;

        private List<MonitorInfo> _monitors = new List<MonitorInfo>();

        private class MonitorChoice
        {
            public MonitorInfo Monitor;
            public string Text;
            public override string ToString() => Text;
        }

        private class SizeChoice
        {
            public int Factor;
            public string Text;
            public override string ToString() => Text;
        }

        /// <param name="configuration">Edited in place when the user saves.</param>
        /// <param name="runningTask">Returns the running capture of this screen, if any, for the preview.</param>
        public CaptureEditForm(HyperionTaskConfiguration configuration, Func<HyperionTask> runningTask, bool isNew)
        {
            _configuration = configuration;
            _runningTask = runningTask;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = isNew ? "Add a screen" : "Edit screen";
            Icon = AppResources.HyperionEnabled;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 700);
            MinimumSize = new Size(640, 480);
            BackColor = Theme.WindowBackground;
            ForeColor = Theme.Text;
            Font = Theme.BodyFont;
            ShowInTaskbar = false;
            MinimizeBox = false;

            // Footer
            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 56,
                Padding = new Padding(20, 12, 20, 12),
                BackColor = Theme.WindowBackground
            };
            Button cancel = Theme.SecondaryButton("Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Margin = new Padding(0);
            Button save = Theme.PrimaryButton("Save");
            save.Click += Save_Click;
            _validation = Theme.Label("", Theme.BodyFont, Theme.Error);
            _validation.Margin = new Padding(0, 6, 16, 0);
            footer.Controls.AddRange(new Control[] { cancel, save, _validation });
            CancelButton = cancel;

            // Scrollable content
            _scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 16, 20, 8), BackColor = Theme.WindowBackground };
            _stack = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Location = new Point(20, 16),
                BackColor = Theme.WindowBackground
            };
            _scroll.Controls.Add(_stack);
            _scroll.ClientSizeChanged += (sender, e) => UpdateWidths();

            // Screen
            CardPanel screen = Theme.Section("Screen", "The monitor whose edges are reproduced by the LEDs. It is followed even if Windows renumbers the screens.");
            _monitor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 440, Margin = new Padding(0, 4, 8, 0) };
            _monitor.SelectedIndexChanged += (sender, e) => { UpdateSizeChoices(); UpdateMonitorHint(); };
            Button refresh = Theme.SecondaryButton("Refresh");
            refresh.Margin = new Padding(0, 3, 0, 0);
            refresh.Click += (sender, e) => LoadMonitors(SelectedMonitor()?.DevicePath ?? _configuration.Dx11MonitorDevicePath);
            screen.Content.Controls.Add(Row(_monitor, refresh));
            _monitorHint = Theme.Hint("");
            screen.Content.Controls.Add(_monitorHint);

            _preview = new PictureBox
            {
                BackColor = Theme.PreviewBackground,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(320, 180),
                Margin = new Padding(0, 8, 0, 4)
            };
            screen.Content.Controls.Add(_preview);
            _previewHint = Theme.Hint("");
            screen.Content.Controls.Add(_previewHint);

            // Image
            CardPanel image = Theme.Section("Image sent to Hyperion",
                "Hyperion only needs a small image to compute the LED colors: a smaller image costs less CPU, GPU and network.");
            _size = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320, Margin = new Padding(0, 4, 0, 0) };
            image.Content.Controls.Add(Field("Size", _size));
            image.Content.Controls.Add(Theme.Hint("1/32 is enough for most LED strips. Use 1/16 for very dense strips."));

            _maxFps = new NumericUpDown { Minimum = 1, Maximum = 240, Width = 80, Margin = new Padding(0, 4, 0, 0) };
            image.Content.Controls.Add(Field("Max FPS", _maxFps));
            image.Content.Controls.Add(Theme.Hint("Frames sent per second at most. 30 to 60 looks smooth; more only costs resources."));

            _gpuDownscale = Theme.CheckBox("Reduce the image on the graphics card (recommended)", true);
            _gpuDownscale.Margin = new Padding(0, 10, 0, 2);
            image.Content.Controls.Add(_gpuDownscale);
            image.Content.Controls.Add(Theme.Hint("Uses less video memory and CPU. Uncheck only if the LEDs stay black with your graphics card."));

            _timeout = new NumericUpDown { Minimum = 16, Maximum = 10000, Increment = 50, Width = 80, Margin = new Padding(0, 4, 0, 0) };
            image.Content.Controls.Add(Field("Frame timeout (ms)", _timeout));
            image.Content.Controls.Add(Theme.Hint("When the screen does not change, the last image is sent again after this delay so Hyperion keeps the colors. Keep it below the message duration of the servers."));

            // Servers
            CardPanel servers = Theme.Section("Hyperion servers", "Each server receives the same image. Hyperion.ng uses FlatBuffers on port 19400; Protobuf (port 19445) is for older versions.");
            _serverRows = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.CardBackground,
                Margin = new Padding(0, 6, 0, 0)
            };
            _serverRows.Controls.Add(ServerRow.Header());
            servers.Content.Controls.Add(_serverRows);
            Button addServer = Theme.SecondaryButton("+ Add server");
            addServer.Click += (sender, e) =>
            {
                ServerRow row = AddServerRow(HyperionServer.BuildUsingDefaultFbsSettings());
                Theme.ScaleIfShown(this, row);
                row.FocusHost();
            };
            Button test = Theme.SecondaryButton("Test connection");
            test.Click += async (sender, e) => await TestServersAsync(test);
            servers.Content.Controls.Add(Row(addServer, test));
            servers.Content.Controls[servers.Content.Controls.Count - 1].Margin = new Padding(0, 8, 0, 0);
            servers.Content.Controls.Add(Theme.Hint("Priority: lower values win in Hyperion (100 to 199). Message duration: how long the colors stay if the capture stops sending."));

            _stack.Controls.AddRange(new Control[] { screen, image, servers });

            Controls.Add(_scroll);
            Controls.Add(footer);
            AcceptButton = null;
            ResumeLayout(false);
            PerformLayout();

            // Values
            _maxFps.Value = Math.Max(_maxFps.Minimum, Math.Min(_maxFps.Maximum, configuration.Dx11MaxFps));
            _timeout.Value = Math.Max(_timeout.Minimum, Math.Min(_timeout.Maximum, configuration.Dx11FrameCaptureTimeout));
            _gpuDownscale.Checked = configuration.Dx11GpuDownscale;
            foreach ( HyperionServer server in configuration.HyperionServers )
                AddServerRow(server.DeepCopy());
            if ( configuration.HyperionServers.Count == 0 )
                AddServerRow(HyperionServer.BuildUsingDefaultFbsSettings());
            LoadMonitors(configuration.Dx11MonitorDevicePath);

            _previewTimer = new Timer { Interval = 200 };
            _previewTimer.Tick += (sender, e) => UpdatePreview();
            _previewTimer.Start();
            UpdatePreview();
            Shown += (sender, e) => UpdateWidths();
            FormClosed += (sender, e) =>
            {
                _previewTimer.Stop();
                _preview.Image?.Dispose();
            };
        }

        private static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                BackColor = Theme.CardBackground,
                Margin = new Padding(0, 0, 0, 4)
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
            text.Margin = new Padding(0, 4, 8, 0);
            FlowLayoutPanel row = Row(text, control);
            row.Margin = new Padding(0, 8, 0, 0);
            return row;
        }

        private void UpdateWidths()
        {
            int width = _scroll.ClientSize.Width - _scroll.Padding.Horizontal;
            if ( width <= 0 )
                return;
            foreach ( Control control in _stack.Controls )
                control.MinimumSize = new Size(width, 0);
        }

        #region Monitor

        private MonitorInfo SelectedMonitor()
        {
            return (_monitor.SelectedItem as MonitorChoice)?.Monitor;
        }

        private void LoadMonitors(string selectedDevicePath)
        {
            try
            {
                _monitors = DisplayInfo.EnumerateMonitors();
            }
            catch ( Exception ex )
            {
                _monitors = new List<MonitorInfo>();
                _monitorHint.Text = $"Unable to list the monitors: {ex.Message}";
            }

            _monitor.BeginUpdate();
            _monitor.Items.Clear();
            MonitorChoice selected = null;
            foreach ( MonitorInfo monitor in _monitors )
            {
                var choice = new MonitorChoice
                {
                    Monitor = monitor,
                    Text = $"{monitor.ShortName}  —  {monitor.Width}×{monitor.Height}  ·  {monitor.AdapterName}"
                };
                _monitor.Items.Add(choice);
                if ( !string.IsNullOrEmpty(selectedDevicePath)
                    ? string.Equals(monitor.DevicePath, selectedDevicePath, StringComparison.OrdinalIgnoreCase)
                    : monitor.AdapterIndex == _configuration.Dx11AdapterIndex && monitor.MonitorIndex == _configuration.Dx11MonitorIndex )
                {
                    selected = choice;
                }
            }

            // The configured monitor is unplugged or off: keep it so that saving does not lose it
            if ( selected == null && !string.IsNullOrEmpty(selectedDevicePath) )
            {
                selected = new MonitorChoice
                {
                    Monitor = new MonitorInfo
                    {
                        DevicePath = selectedDevicePath,
                        FriendlyName = _configuration.Dx11MonitorName,
                        AdapterIndex = _configuration.Dx11AdapterIndex,
                        MonitorIndex = _configuration.Dx11MonitorIndex
                    },
                    Text = $"{_configuration.Dx11MonitorName ?? "Unknown monitor"}  —  not connected"
                };
                _monitor.Items.Add(selected);
            }
            _monitor.EndUpdate();

            if ( selected != null )
                _monitor.SelectedItem = selected;
            else if ( _monitor.Items.Count > 0 )
                _monitor.SelectedIndex = 0;
            UpdateSizeChoices();
            UpdateMonitorHint();
        }

        private void UpdateMonitorHint()
        {
            MonitorInfo monitor = SelectedMonitor();
            if ( monitor == null )
                _monitorHint.Text = "No monitor found.";
            else if ( monitor.Width == 0 )
                _monitorHint.Text = "This monitor is not connected right now. The capture will start as soon as it is back.";
            else if ( string.IsNullOrEmpty(monitor.DevicePath) )
                _monitorHint.Text = $"Windows does not give an identity for this monitor: it is identified by its position (adapter {monitor.AdapterIndex}, output {monitor.MonitorIndex}).";
            else
                _monitorHint.Text = $"{monitor.GdiDeviceName} on {monitor.AdapterName}";
        }

        private void UpdateSizeChoices()
        {
            MonitorInfo monitor = SelectedMonitor();
            int width = monitor != null && monitor.Width > 0 ? monitor.Width : 3840;
            int height = monitor != null && monitor.Height > 0 ? monitor.Height : 2160;
            int selectedFactor = (_size.SelectedItem as SizeChoice)?.Factor ?? _configuration.Dx11ImageScalingFactor;

            IEnumerable<int> factors = SCALING_FACTORS;
            if ( !SCALING_FACTORS.Contains(selectedFactor) )
                factors = factors.Append(selectedFactor).OrderBy(factor => factor);

            _size.BeginUpdate();
            _size.Items.Clear();
            foreach ( int factor in factors )
            {
                string note = factor == HyperionTaskConfiguration.DEFAULT_SCALING_FACTOR ? "  (recommended)" : "";
                var choice = new SizeChoice { Factor = factor, Text = $"1/{factor}  —  {Math.Max(1, width / factor)} × {Math.Max(1, height / factor)} px{note}" };
                _size.Items.Add(choice);
                if ( factor == selectedFactor )
                    _size.SelectedItem = choice;
            }
            _size.EndUpdate();
        }

        private void UpdatePreview()
        {
            HyperionTask task = _runningTask();
            if ( task != null && task.State == HyperionTask.TaskState.Capturing && task.TryGetPreview(out byte[] rgb, out int width, out int height) )
            {
                if ( !ReferenceEquals(_preview.Tag, rgb) )
                {
                    Image previous = _preview.Image;
                    _preview.Image = MiscUtils.RgbArrayToBitmap(rgb, width, height);
                    _preview.Tag = rgb;
                    previous?.Dispose();
                }
                _previewHint.Text = $"Live: {width}×{height} px sent at {task.FramesPerSecond:0} FPS (saved settings).";
            }
            else
            {
                _previewHint.Text = task == null
                    ? "The preview shows the image sent to Hyperion while this screen is being captured."
                    : "Waiting for the capture…";
            }
        }

        #endregion

        #region Servers

        private ServerRow AddServerRow(HyperionServer server)
        {
            var row = new ServerRow(server);
            row.RemoveRequested += (sender, e) =>
            {
                _serverRows.Controls.Remove(row);
                row.Dispose();
            };
            _serverRows.Controls.Add(row);
            return row;
        }

        private IEnumerable<ServerRow> ServerRows => _serverRows.Controls.OfType<ServerRow>();

        private async Task TestServersAsync(Button button)
        {
            button.Enabled = false;
            try
            {
                var tests = ServerRows.Select(async row =>
                {
                    HyperionServer server = row.GetServer();
                    if ( string.IsNullOrWhiteSpace(server.Host) )
                    {
                        row.SetTestResult(false, "Address missing");
                        return;
                    }
                    row.SetTestResult(null, "Testing…");
                    try
                    {
                        using ( var client = new TcpClient() )
                        {
                            Task connect = client.ConnectAsync(server.Host, server.Port);
                            if ( await Task.WhenAny(connect, Task.Delay(2500)) != connect )
                                throw new TimeoutException("No answer");
                            await connect;
                        }
                        row.SetTestResult(true, "Reachable");
                    }
                    catch ( Exception ex )
                    {
                        row.SetTestResult(false, ex is SocketException socketException ? socketException.SocketErrorCode.ToString() : ex.Message);
                    }
                }).ToList();
                await Task.WhenAll(tests);
            }
            finally
            {
                button.Enabled = true;
            }
        }

        #endregion

        private void Save_Click(object sender, EventArgs e)
        {
            MonitorInfo monitor = SelectedMonitor();
            if ( monitor == null )
            {
                _validation.Text = "Choose a monitor.";
                return;
            }
            List<HyperionServer> servers = ServerRows.Select(row => row.GetServer()).ToList();
            if ( servers.Count == 0 || servers.Any(server => string.IsNullOrWhiteSpace(server.Host)) )
            {
                _validation.Text = "Each server needs an address.";
                return;
            }

            _configuration.CaptureMethod = CaptureMethod.DX11;
            _configuration.Dx11MonitorDevicePath = monitor.DevicePath;
            _configuration.Dx11MonitorName = monitor.ShortName ?? _configuration.Dx11MonitorName;
            _configuration.Dx11AdapterIndex = monitor.AdapterIndex;
            _configuration.Dx11MonitorIndex = monitor.MonitorIndex;
            _configuration.Dx11ImageScalingFactor = (_size.SelectedItem as SizeChoice)?.Factor ?? HyperionTaskConfiguration.DEFAULT_SCALING_FACTOR;
            _configuration.Dx11MaxFps = (int) _maxFps.Value;
            _configuration.Dx11FrameCaptureTimeout = (int) _timeout.Value;
            _configuration.Dx11GpuDownscale = _gpuDownscale.Checked;
            _configuration.HyperionServers = servers;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    /// <summary>
    /// One Hyperion server in <see cref="CaptureEditForm"/>.
    /// </summary>
    internal class ServerRow : FlowLayoutPanel
    {
        private static readonly int[] COLUMN_WIDTHS = { 180, 170, 70, 70, 90 };

        private readonly ComboBox _protocol;
        private readonly TextBox _host;
        private readonly NumericUpDown _port;
        private readonly NumericUpDown _priority;
        private readonly NumericUpDown _duration;
        private readonly Label _result;

        public event EventHandler RemoveRequested;

        private class ProtocolChoice
        {
            public HyperionServerProtocol Protocol;
            public string Text;
            public override string ToString() => Text;
        }

        private static FlowLayoutPanel NewRow()
        {
            return new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                BackColor = Theme.CardBackground,
                Margin = new Padding(0, 0, 0, 4)
            };
        }

        public static Control Header()
        {
            FlowLayoutPanel header = NewRow();
            string[] titles = { "Protocol", "Address", "Port", "Priority", "Duration (ms)" };
            for ( int i = 0; i < titles.Length; i++ )
            {
                Label label = Theme.Label(titles[i], Theme.SmallFont, Theme.MutedText);
                label.AutoSize = false;
                label.Size = new Size(COLUMN_WIDTHS[i], 18);
                label.Margin = new Padding(0, 0, 6, 0);
                header.Controls.Add(label);
            }
            return header;
        }

        public ServerRow(HyperionServer server)
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = false;
            BackColor = Theme.CardBackground;
            Margin = new Padding(0, 0, 0, 4);

            _protocol = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = COLUMN_WIDTHS[0], Margin = new Padding(0, 0, 6, 0) };
            var flatBuffers = new ProtocolChoice { Protocol = HyperionServerProtocol.FLAT_BUFFERS, Text = "FlatBuffers (Hyperion.ng)" };
            var protobuf = new ProtocolChoice { Protocol = HyperionServerProtocol.PROTOCOL_BUFFERS, Text = "Protobuf" };
            _protocol.Items.AddRange(new object[] { flatBuffers, protobuf });
            _protocol.SelectedItem = server.Protocol == HyperionServerProtocol.PROTOCOL_BUFFERS ? protobuf : flatBuffers;

            _host = new TextBox { Text = server.Host == "0.0.0.0" ? "" : server.Host, Width = COLUMN_WIDTHS[1], Margin = new Padding(0, 0, 6, 0), PlaceholderText = "192.168.1.10" };
            _port = Number(1, 65535, server.Port, COLUMN_WIDTHS[2]);
            _priority = Number(HyperionServer.MIN_PRIORITY, HyperionServer.MAX_PRIORITY, server.Priority, COLUMN_WIDTHS[3]);
            _duration = Number(-1, 600000, server.MessageDuration, COLUMN_WIDTHS[4]);
            _duration.Increment = 100;

            // Switching protocol: switch to its default port if the port was the other default
            _protocol.SelectedIndexChanged += (sender, e) =>
            {
                HyperionServerProtocol protocol = ((ProtocolChoice) _protocol.SelectedItem).Protocol;
                int otherDefault = HyperionServer.DefaultPort(protocol == HyperionServerProtocol.FLAT_BUFFERS
                    ? HyperionServerProtocol.PROTOCOL_BUFFERS : HyperionServerProtocol.FLAT_BUFFERS);
                if ( _port.Value == otherDefault )
                    _port.Value = HyperionServer.DefaultPort(protocol);
            };

            Button remove = Theme.SecondaryButton("✕");
            remove.Padding = new Padding(4, 0, 4, 0);
            remove.Margin = new Padding(0, 0, 6, 0);
            remove.Click += (sender, e) => RemoveRequested?.Invoke(this, EventArgs.Empty);
            new ToolTip().SetToolTip(remove, "Remove this server");

            _result = Theme.Label("", Theme.SmallFont, Theme.MutedText);
            _result.Margin = new Padding(0, 4, 0, 0);

            Controls.AddRange(new Control[] { _protocol, _host, _port, _priority, _duration, remove, _result });
        }

        private static NumericUpDown Number(int minimum, int maximum, int value, int width)
        {
            return new NumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                Value = Math.Max(minimum, Math.Min(maximum, value)),
                Width = width,
                Margin = new Padding(0, 0, 6, 0)
            };
        }

        public void FocusHost()
        {
            _host.Focus();
        }

        public HyperionServer GetServer()
        {
            return new HyperionServer
            {
                Protocol = ((ProtocolChoice) _protocol.SelectedItem).Protocol,
                Host = _host.Text.Trim(),
                Port = (int) _port.Value,
                Priority = (int) _priority.Value,
                MessageDuration = (int) _duration.Value
            };
        }

        /// <param name="success">null while the test is running.</param>
        public void SetTestResult(bool? success, string text)
        {
            _result.Text = success == true ? "✓ " + text : success == false ? "✕ " + text : text;
            _result.ForeColor = success == true ? Theme.Success : success == false ? Theme.Error : Theme.MutedText;
        }
    }
}
