using HyperionScreenCap.Helper;
using HyperionScreenCap.Model;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace HyperionScreenCap
{
    /// <summary>
    /// One captured screen in the settings window: live preview, settings summary, status and actions.
    /// </summary>
    internal class TaskCard : Panel
    {
        private const int CARD_HEIGHT = 136;
        private const int PREVIEW_WIDTH = 192;
        private const int PREVIEW_HEIGHT = 108;

        private readonly PictureBox _preview;
        private readonly Label _name;
        private readonly Label _details;
        private readonly Label _servers;
        private readonly Label _statusDot;
        private readonly Label _status;
        private readonly FlowLayoutPanel _actions;
        private readonly CheckBox _enabled;

        public HyperionTaskConfiguration Configuration { get; }

        public event EventHandler EditRequested;
        public event EventHandler DeleteRequested;
        public event EventHandler EnabledToggled;

        public TaskCard(HyperionTaskConfiguration configuration)
        {
            Configuration = configuration;
            DoubleBuffered = true;
            BackColor = Theme.WindowBackground;
            Height = CARD_HEIGHT;
            Margin = new Padding(0, 0, 0, 12);

            _preview = new PictureBox
            {
                BackColor = Theme.PreviewBackground,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(PREVIEW_WIDTH, PREVIEW_HEIGHT),
                Cursor = Cursors.Hand
            };
            _preview.Paint += Preview_Paint;
            _preview.DoubleClick += (sender, e) => EditRequested?.Invoke(this, EventArgs.Empty);

            _name = InfoLabel(Theme.HeadingFont, Theme.Text);
            _details = InfoLabel(Theme.SmallFont, Theme.MutedText);
            _servers = InfoLabel(Theme.SmallFont, Theme.MutedText);
            _statusDot = InfoLabel(Theme.BodyFont, Theme.MutedText);
            _statusDot.Text = "●";
            _statusDot.AutoEllipsis = false;
            _status = InfoLabel(Theme.BodyFont, Theme.Text);

            _enabled = new CheckBox
            {
                Text = "Enabled",
                Checked = configuration.Enabled,
                AutoSize = true,
                ForeColor = Theme.Text,
                BackColor = Theme.CardBackground,
                Margin = new Padding(0, 5, 12, 0)
            };
            _enabled.CheckedChanged += (sender, e) =>
            {
                Configuration.Enabled = _enabled.Checked;
                EnabledToggled?.Invoke(this, EventArgs.Empty);
            };
            Button edit = Theme.SecondaryButton("Edit");
            edit.Click += (sender, e) => EditRequested?.Invoke(this, EventArgs.Empty);
            Button delete = Theme.SecondaryButton("Delete");
            delete.Margin = new Padding(0);
            delete.Click += (sender, e) => DeleteRequested?.Invoke(this, EventArgs.Empty);

            _actions = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                BackColor = Theme.CardBackground,
                Margin = new Padding(0)
            };
            _actions.Controls.AddRange(new Control[] { _enabled, edit, delete });

            Controls.AddRange(new Control[] { _preview, _name, _details, _servers, _statusDot, _status, _actions });
            RefreshSummary();
            UpdateStatus(null, false);
        }

        private Label InfoLabel(Font font, Color color)
        {
            return new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Font = font,
                ForeColor = color,
                BackColor = Theme.CardBackground,
                UseMnemonic = false
            };
        }

        /// <summary>
        /// Updates the texts describing the configuration (after an edit).
        /// </summary>
        public void RefreshSummary()
        {
            HyperionTaskConfiguration task = Configuration;
            _name.Text = !string.IsNullOrEmpty(task.Dx11MonitorName)
                ? task.Dx11MonitorName
                : $"Adapter {task.Dx11AdapterIndex}, monitor {task.Dx11MonitorIndex}";

            var details = new List<string> { $"1/{task.Dx11ImageScalingFactor} size", $"{task.Dx11MaxFps} FPS max" };
            if ( task.Dx11GpuDownscale )
                details.Add("GPU downscale");
            _details.Text = string.Join("  ·  ", details);

            _servers.Text = task.HyperionServers.Count == 0
                ? "No Hyperion server"
                : "→ " + string.Join(",  ", task.HyperionServers.Select(server =>
                    $"{server.Host}:{server.Port} ({(server.Protocol == HyperionServerProtocol.FLAT_BUFFERS ? "FlatBuffers" : "Protobuf")})"));
            if ( _enabled.Checked != task.Enabled )
                _enabled.Checked = task.Enabled;
        }

        /// <summary>
        /// Shows the live state of the running capture, or why it is not running.
        /// </summary>
        public void UpdateStatus(HyperionTask task, bool captureEnabled)
        {
            string text;
            Color color;
            if ( !Configuration.Enabled )
            {
                text = "Disabled";
                color = Theme.MutedText;
            }
            else if ( task == null )
            {
                text = captureEnabled ? "Not running (save to apply the changes)" : "Stopped";
                color = Theme.MutedText;
            }
            else
            {
                List<HyperionTask.ServerState> servers = task.GetServerStates();
                int connected = servers.Count(server => server.Connected);
                string serverText = $"{connected}/{servers.Count} server{(servers.Count > 1 ? "s" : "")} connected";
                switch ( task.State )
                {
                    case HyperionTask.TaskState.Capturing:
                        string size = task.CaptureWidth > 0 ? $"  ·  {task.CaptureWidth}×{task.CaptureHeight} px" : "";
                        text = $"Sending {task.FramesPerSecond:0} FPS  ·  {serverText}{size}";
                        color = connected == servers.Count ? Theme.Success : Theme.Warning;
                        break;
                    case HyperionTask.TaskState.WaitingForServer:
                        text = "Waiting for the Hyperion server…";
                        color = Theme.Warning;
                        break;
                    case HyperionTask.TaskState.Retrying:
                        text = $"Retrying: {task.LastError}";
                        color = Theme.Error;
                        break;
                    case HyperionTask.TaskState.Starting:
                        text = "Starting…";
                        color = Theme.Warning;
                        break;
                    default:
                        text = "Stopped";
                        color = Theme.MutedText;
                        break;
                }
                if ( !string.IsNullOrEmpty(task.MonitorName) && string.IsNullOrEmpty(Configuration.Dx11MonitorName) )
                    _name.Text = task.MonitorName;
            }

            if ( _status.Text != text )
                _status.Text = text;
            _statusDot.ForeColor = color;
            UpdatePreview(task);
        }

        private void UpdatePreview(HyperionTask task)
        {
            if ( task != null && task.State == HyperionTask.TaskState.Capturing && task.TryGetPreview(out byte[] rgb, out int width, out int height) )
            {
                if ( !ReferenceEquals(_preview.Tag, rgb) )
                {
                    Image previous = _preview.Image;
                    _preview.Image = MiscUtils.RgbArrayToBitmap(rgb, width, height);
                    _preview.Tag = rgb;
                    previous?.Dispose();
                }
            }
            else if ( _preview.Image != null )
            {
                Image previous = _preview.Image;
                _preview.Image = null;
                _preview.Tag = null;
                previous.Dispose();
            }
        }

        private void Preview_Paint(object sender, PaintEventArgs e)
        {
            if ( _preview.Image != null )
                return;
            TextRenderer.DrawText(e.Graphics, "No preview", Theme.SmallFont, _preview.ClientRectangle, Color.FromArgb(140, 140, 140),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int padding = Theme.Scale(this, 14);
            int gap = Theme.Scale(this, 16);
            Height = Theme.Scale(this, CARD_HEIGHT);

            _preview.Bounds = new Rectangle(padding, padding, Theme.Scale(this, PREVIEW_WIDTH), Height - 2 * padding);

            Size actionsSize = _actions.PreferredSize;
            _actions.Bounds = new Rectangle(Width - padding - actionsSize.Width, padding, actionsSize.Width, actionsSize.Height);

            int left = _preview.Right + gap;
            int right = _actions.Left - gap;
            int fullRight = Width - padding;
            int y = padding - Theme.Scale(this, 2);
            _name.Bounds = new Rectangle(left, y, Math.Max(10, right - left), _name.Font.Height + 4);
            y = _name.Bottom + Theme.Scale(this, 4);
            _details.Bounds = new Rectangle(left, y, Math.Max(10, fullRight - left), _details.Font.Height + 2);
            y = _details.Bottom + Theme.Scale(this, 2);
            _servers.Bounds = new Rectangle(left, y, Math.Max(10, fullRight - left), _servers.Font.Height + 2);

            int statusHeight = _status.Font.Height + 4;
            int statusTop = _preview.Bottom - statusHeight;
            int dotWidth = Theme.Scale(this, 16);
            _statusDot.Bounds = new Rectangle(left, statusTop, dotWidth, statusHeight);
            _status.Bounds = new Rectangle(left + dotWidth, statusTop, Math.Max(10, fullRight - left - dotWidth), statusHeight);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using ( GraphicsPath path = Theme.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), Theme.Scale(this, 6)) )
            using ( var fill = new SolidBrush(Theme.CardBackground) )
            using ( var border = new Pen(Theme.Border) )
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if ( disposing )
            {
                _preview.Image?.Dispose();
                _preview.Image = null;
            }
            base.Dispose(disposing);
        }
    }
}
