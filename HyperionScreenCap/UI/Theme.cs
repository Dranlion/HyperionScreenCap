using HyperionScreenCap.Config;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace HyperionScreenCap
{
    /// <summary>
    /// Colors, fonts and small control factories shared by the windows.
    /// </summary>
    internal static class Theme
    {
        public static void Apply(AppTheme theme)
        {
            try
            {
#pragma warning disable WFO5001
                Application.SetColorMode(theme switch
                {
                    AppTheme.Light => SystemColorMode.Classic,
                    AppTheme.Dark => SystemColorMode.Dark,
                    _ => SystemColorMode.System
                });
#pragma warning restore WFO5001
            }
            catch ( Exception )
            {
                // Color modes are a recent WinForms feature: keep the classic look if unavailable
            }
        }

        public static bool IsDark
        {
            get
            {
                try
                {
#pragma warning disable WFO5001
                    return Application.IsDarkModeEnabled;
#pragma warning restore WFO5001
                }
                catch ( Exception )
                {
                    return false;
                }
            }
        }

        public static Color WindowBackground => IsDark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243);
        public static Color NavigationBackground => IsDark ? Color.FromArgb(28, 28, 28) : Color.FromArgb(235, 235, 235);
        public static Color CardBackground => IsDark ? Color.FromArgb(45, 45, 45) : Color.White;
        public static Color Border => IsDark ? Color.FromArgb(64, 64, 64) : Color.FromArgb(222, 222, 222);
        public static Color Text => IsDark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(26, 26, 26);
        public static Color MutedText => IsDark ? Color.FromArgb(170, 170, 170) : Color.FromArgb(96, 96, 96);
        public static Color Accent => IsDark ? Color.FromArgb(76, 194, 255) : Color.FromArgb(0, 103, 192);
        public static Color AccentText => IsDark ? Color.Black : Color.White;
        public static Color NavigationSelected => IsDark ? Color.FromArgb(55, 55, 55) : Color.FromArgb(220, 220, 220);
        public static Color Success => IsDark ? Color.FromArgb(108, 203, 95) : Color.FromArgb(16, 124, 16);
        public static Color Warning => IsDark ? Color.FromArgb(252, 225, 0) : Color.FromArgb(157, 93, 0);
        public static Color Error => IsDark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28);
        public static Color PreviewBackground => Color.FromArgb(12, 12, 12);

        private static Font _title, _heading, _body, _bodyBold, _small;
        public static Font TitleFont => _title ??= new Font("Segoe UI Semibold", 15f);
        public static Font HeadingFont => _heading ??= new Font("Segoe UI Semibold", 11f);
        public static Font BodyFont => _body ??= new Font("Segoe UI", 9f);
        public static Font BodyBoldFont => _bodyBold ??= new Font("Segoe UI Semibold", 9f);
        public static Font SmallFont => _small ??= new Font("Segoe UI", 8.25f);

        /// <summary>
        /// Converts a size given at 96 DPI for the control's current DPI.
        /// </summary>
        public static int Scale(Control control, int pixels)
        {
            return (int) Math.Round(pixels * control.DeviceDpi / 96.0);
        }

        /// <summary>
        /// Controls created after the window was shown are not scaled by WinForms: scale them now.
        /// </summary>
        public static void ScaleIfShown(Form form, Control control)
        {
            if ( form.IsHandleCreated && form.DeviceDpi != 96 )
            {
                float factor = form.DeviceDpi / 96f;
                control.Scale(new SizeF(factor, factor));
            }
        }

        public static Label Label(string text, Font font = null, Color? color = null)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = font ?? BodyFont,
                ForeColor = color ?? Text,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 0, 4),
                UseMnemonic = false
            };
        }

        /// <summary>
        /// Muted text wrapping at the given width.
        /// </summary>
        public static Label Hint(string text, int maxWidth = 560)
        {
            var label = Label(text, SmallFont, MutedText);
            label.MaximumSize = new Size(maxWidth, 0);
            return label;
        }

        public static Button PrimaryButton(string text)
        {
            var button = BaseButton(text);
            button.BackColor = Accent;
            button.ForeColor = AccentText;
            button.FlatAppearance.BorderColor = Accent;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(Accent, 0.15f);
            button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(Accent, 0.05f);
            button.Font = BodyBoldFont;
            return button;
        }

        public static Button SecondaryButton(string text)
        {
            var button = BaseButton(text);
            button.BackColor = CardBackground;
            button.ForeColor = Text;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.MouseOverBackColor = NavigationSelected;
            button.FlatAppearance.MouseDownBackColor = Border;
            return button;
        }

        private static Button BaseButton(string text)
        {
            var button = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                Padding = new Padding(10, 3, 10, 3),
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 1;
            return button;
        }

        public static CheckBox CheckBox(string text, bool isChecked)
        {
            return new CheckBox
            {
                Text = text,
                Checked = isChecked,
                AutoSize = true,
                ForeColor = Text,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 2, 0, 6),
                UseMnemonic = false
            };
        }

        /// <summary>
        /// White (or dark grey) rounded block grouping related settings, with a title.
        /// </summary>
        public static CardPanel Section(string title, string description = null)
        {
            var card = new CardPanel();
            card.Content.Controls.Add(Label(title, HeadingFont));
            if ( !string.IsNullOrEmpty(description) )
                card.Content.Controls.Add(Hint(description));
            return card;
        }

        public static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int diameter = Math.Max(1, radius * 2);
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>
    /// Rounded panel with a border. Its <see cref="Content"/> stacks the controls vertically.
    /// </summary>
    internal class CardPanel : Panel
    {
        public FlowLayoutPanel Content { get; }

        public CardPanel()
        {
            DoubleBuffered = true;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = Theme.WindowBackground;
            Padding = new Padding(16, 12, 16, 12);
            Margin = new Padding(0, 0, 0, 12);
            Content = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.CardBackground,
                Location = new Point(Padding.Left, Padding.Top),
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            Controls.Add(Content);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using ( GraphicsPath path = Theme.RoundedRectangle(bounds, Theme.Scale(this, 6)) )
            using ( var fill = new SolidBrush(Theme.CardBackground) )
            using ( var border = new Pen(Theme.Border) )
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }
    }
}
