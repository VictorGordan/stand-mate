using System;
using System.Drawing;
using System.Windows.Forms;

namespace StandMate.UI
{
    /// <summary>
    /// Explicit DPI scaling for one window: every size goes through <see cref="S(int)"/> and fonts are
    /// pixel-sized for the window's monitor. This gives crisp, correctly sized UI on mixed-DPI
    /// multi-monitor setups (WinForms' own auto-scaling on .NET Framework is unreliable there).
    /// </summary>
    internal sealed class Ui : IDisposable
    {
        public readonly float Scale;
        /// <summary>Type scale (px at 96 DPI): page title 24, section 16, body 13, notes 12.</summary>
        public readonly Font Text, Semibold, Small, Heading, Section, Brand;

        /// <summary>Line height of wrapped text, as a multiple of the font size.</summary>
        public const float LineSpacing = 1.5f;

        /// <summary>Corner radius of boxes, buttons and inputs (px at 96 DPI).</summary>
        public const int Radius = 6;

        // Spacing scale (px at 96 DPI). Every gap on a page is one of these, and the closer two things belong
        // together, the smaller their gap.
        /// <summary>A row and the note that explains it; check boxes stacked in one group.</summary>
        public const int GapTight = 4;
        /// <summary>Controls side by side in a row; paragraphs one after another.</summary>
        public const int GapInline = 8;
        /// <summary>Rows of a form.</summary>
        public const int GapRow = 16;
        /// <summary>Groups of rows (also around a divider), and the page's intro to its first row.</summary>
        public const int GapGroup = 24;
        /// <summary>Above a section title.</summary>
        public const int GapSection = 32;

        public Ui(float scale)
        {
            Scale = scale <= 0 ? 1f : scale;
            Text = Px("Segoe UI", 13f);
            Semibold = Px("Segoe UI Semibold", 13f);
            Small = Px("Segoe UI", 12f);
            Heading = Px("Segoe UI Semibold", 24f);
            Section = Px("Segoe UI Semibold", 16f);
            Brand = Px("Segoe UI Semibold", 21f);
        }

        public static Ui ForScreen(Screen s) => new Ui(Screens.Scale(s));

        private Font Px(string family, float px) => new Font(family, px * Scale, FontStyle.Regular, GraphicsUnit.Pixel);

        public int S(int v) => (int)Math.Round(v * Scale);
        public Size S(int w, int h) => new Size(S(w), S(h));
        public Padding P(int l, int t, int r, int b) => new Padding(S(l), S(t), S(r), S(b));

        public void Dispose()
        {
            Text.Dispose(); Semibold.Dispose(); Small.Dispose(); Heading.Dispose(); Section.Dispose(); Brand.Dispose();
        }

        // ---------------- control factories ----------------

        /// <summary>Height of a row of controls (buttons, inputs), px at 96 DPI.</summary>
        public const int RowHeight = 32;

        /// <summary>A one-line label, level with the controls in its row.</summary>
        public TextBlock Label(string text, bool muted = false, Font font = null) => new TextBlock(S(2000), 0, S(RowHeight))
        {
            Text = text,
            ForeColor = muted ? Theme.Muted : Theme.Text,
            Font = font ?? Text,
            Margin = P(0, 0, GapInline, 0),
        };

        /// <summary>A fixed-width label column so rows line up.</summary>
        public TextBlock Field(string text, int width) => new TextBlock(S(width), S(width), S(RowHeight))
        {
            Text = text,
            ForeColor = Theme.Muted,
            Font = Text,
            Margin = new Padding(0),
        };

        /// <summary>A page's title.</summary>
        public TextBlock Title(string text) => new TextBlock(S(2000), 0, 0, 1.25f)
        {
            Text = text,
            Font = Heading,
            ForeColor = Theme.Text,
            Margin = P(0, 0, 0, 10),
        };

        /// <summary>A muted paragraph, wrapped to <paramref name="width"/> with <see cref="LineSpacing"/>.</summary>
        public TextBlock Paragraph(string text, int width, int bottom = GapInline, Font font = null) => new TextBlock(S(width))
        {
            Text = text,
            Font = font ?? Text,
            ForeColor = Theme.Muted,
            Margin = P(0, 0, 0, bottom),
        };

        /// <summary>A section's title: <see cref="GapSection"/> below what comes before it (which ends with a row's gap).</summary>
        public TextBlock SectionTitle(string text) => new TextBlock(S(2000), 0, 0, 1.25f)
        {
            Text = text,
            Font = Section,
            ForeColor = Theme.Text,
            Margin = P(0, GapSection - GapRow, 0, GapRow),
        };

        public RoundButton Button(string text, EventHandler onClick, bool accent = false)
        {
            var b = new RoundButton(this)
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Font = accent ? Semibold : Text,
                Padding = P(10, 2, 10, 2),
                Margin = P(0, 0, GapInline, 0),
                MinimumSize = new Size(0, S(RowHeight)),
                Cursor = Cursors.Hand,
                UseMnemonic = false,
                Accent = accent,
            };
            if (onClick != null) b.Click += onClick;
            return b;
        }

        public static void StyleButton(Button b, bool accent)
        {
            if (b is RoundButton r) r.Accent = accent;
        }

        public CheckBox Check(string text, bool value, Action<bool> onChange)
        {
            var c = new DarkCheckBox(this)
            {
                Text = text,
                Checked = value,
                AutoSize = true,
                ForeColor = Theme.Text,
                Font = Text,
                Margin = P(0, GapTight / 2, 0, GapTight / 2), // stacked check boxes sit GapTight apart
                Cursor = Cursors.Hand,
            };
            c.CheckedChanged += (s, e) => onChange?.Invoke(c.Checked);
            return c;
        }

        /// <summary>A one-line text input in the app's style (see <see cref="TextInput"/>).</summary>
        public TextInput TextBox(string text, int width) => new TextInput(this, text, S(width));

        /// <summary>
        /// A drop-down in the app's style (see <see cref="DropDown"/>). <paramref name="itemFont"/> optionally gives each
        /// item in the open list its own font (e.g. a font picker); null means the normal font.
        /// </summary>
        public DropDown Combo(int width, Func<int, Font> itemFont = null) => new DropDown(this)
        {
            Font = Text,
            Size = S(width, RowHeight),
            Margin = P(0, 0, GapInline, 0),
            ItemFont = itemFont,
        };

        /// <summary>An ⓘ that explains the control beside it; <paramref name="height"/> (px) matches that control's.</summary>
        public InfoIcon Info(string text, int height) => new InfoIcon(this, text, height);

        /// <summary>A faint horizontal line across a page.</summary>
        public Control Divider(int width, int top, int bottom) => new Panel
        {
            Size = new Size(S(width), Math.Max(1, (int)Scale)),
            BackColor = Theme.Divider,
            Margin = P(0, top, 0, bottom),
        };

        /// <summary>A muted paragraph after a bullet, its lines hanging clear of the bullet.</summary>
        public Control Bullet(string text, int width, int bottom = GapInline)
        {
            var dot = new TextBlock(S(16), S(16)) { Text = "•", Font = Text, ForeColor = Theme.Muted, Margin = Padding.Empty };
            var row = Row(dot, Paragraph(text, width - 16, 0));
            row.Margin = P(0, 0, 0, bottom);
            return row;
        }

        /// <param name="decimals">Shows value / 10^decimals, e.g. 724 with 1 decimal and " cm" reads "72.4 cm".</param>
        public NumberBox Number(int min, int max, int value, int step, string suffix, Action<int> onChange, int decimals = 0)
        {
            var n = new NumberBox(this, min, max, value, step, suffix, decimals);
            if (onChange != null) n.ValueChanged += onChange;
            return n;
        }

        public FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = P(0, 0, 0, GapRow),
                BackColor = Color.Transparent,
            };
            row.Controls.AddRange(controls);
            return row;
        }

        public FlowLayoutPanel Column() => new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0),
            BackColor = Color.Transparent,
        };
    }

    /// <summary>
    /// Tooltip drawn in the app's style: dark surface, thin border, light text wrapped to a comfortable width.
    /// Reads the theme when shown, so it follows theme changes.
    /// </summary>
    internal sealed class DarkToolTip : ToolTip
    {
        private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left;
        private readonly Font _font;
        private readonly int _pad, _maxWidth;

        /// <param name="font">Owned by the caller; must outlive the tooltip.</param>
        public DarkToolTip(Font font, float scale, int maxWidth = 380)
        {
            _font = font;
            _pad = (int)Math.Round(8 * scale);
            _maxWidth = (int)Math.Round(maxWidth * scale);
            OwnerDraw = true;
            ShowAlways = true;
            InitialDelay = 250;
            ReshowDelay = 100;
            AutoPopDelay = 30000;
            UseAnimation = false;
            UseFading = false;
            Popup += (s, e) =>
            {
                var t = TextRenderer.MeasureText(GetToolTip(e.AssociatedControl), _font, new Size(_maxWidth, int.MaxValue), Flags);
                e.ToolTipSize = new Size(t.Width + 2 * _pad, t.Height + 2 * _pad);
            };
            Draw += (s, e) =>
            {
                var g = e.Graphics;
                using (var bg = new SolidBrush(Theme.Surface)) g.FillRectangle(bg, e.Bounds);
                using (var pen = new Pen(Theme.Border))
                    g.DrawRectangle(pen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
                var r = Rectangle.Inflate(e.Bounds, -_pad, -_pad);
                TextRenderer.DrawText(g, e.ToolTipText, _font, r, Theme.Text, Flags);
            };
        }
    }

    /// <summary>
    /// Check box drawn in the app's style, ○ for on and × for off: on is an accent box with a ○ in the background
    /// colour, off the same in grey: a grey box with an × in the background colour.
    /// </summary>
    internal sealed class DarkCheckBox : CheckBox
    {
        private readonly Ui _ui;
        private bool _hover;


        public DarkCheckBox(Ui ui)
        {
            _ui = ui;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            var t = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            int box = _ui.S(16);
            return new Size(box + _ui.S(10) + t.Width + _ui.S(2), Math.Max(box, t.Height) + _ui.S(6));
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            int box = _ui.S(16);
            var r = new RectangleF(0.5f, (Height - box) / 2f, box - 1, box - 1);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            // On and off are a pair: on is an accent box with a ○ in the background colour, off a grey box with an × in
            // the background colour. The marks are the same size and stroke.
            var ink = _hover ? Theme.AccentHover : Theme.Accent;
            float stroke = Math.Max(2f, _ui.Scale * 2.4f); // "Bold": heavy enough to read at a glance
            float mark = r.Width * 0.56f; // the × and the ○ both fill a square this big, ink included
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (var path = Theme.RoundedRect(r, _ui.S(3)))
            {
                if (Checked)
                {
                    using (var b = new SolidBrush(ink)) g.FillPath(b, path);
                    // The pen is centred on the circle (its ink reaches stroke/2 further out). A circle looks smaller than an
                    // × in the same square, so it's drawn a little larger to match by eye.
                    float d = mark * 1.2f - stroke;
                    using (var pen = new Pen(Theme.Bg, stroke)) g.DrawEllipse(pen, cx - d / 2f, cy - d / 2f, d, d);
                }
                else
                {
                    // Off is greyed out: a grey box with the × in the background colour, like on's ○.
                    var grey = _hover ? Theme.Blend(Theme.Muted, Theme.Text, 0.5f) : Theme.Muted;
                    using (var b = new SolidBrush(grey)) g.FillPath(b, path);
                    float a = (mark - stroke) / 2f; // round caps reach stroke/2 past the ends
                    using (var pen = new Pen(Theme.Bg, stroke))
                    {
                        pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                        g.DrawLine(pen, cx - a, cy - a, cx + a, cy + a);
                        g.DrawLine(pen, cx + a, cy - a, cx - a, cy + a);
                    }
                }
            }
            var textRect = new Rectangle(box + _ui.S(10), TextMetrics.CenterOffset(Font), Width - box - _ui.S(10), Height);
            TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? Theme.Text : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }
}
