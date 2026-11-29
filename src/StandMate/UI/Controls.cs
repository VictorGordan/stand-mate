using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace StandMate.UI
{
    /// <summary>
    /// Compact dark number input: [−] value [+] in one rounded box. The − and + sit on their own lighter fill, light
    /// up in the accent on hover and repeat while held; also mouse wheel, arrow keys and typing (negatives too).
    /// </summary>
    internal sealed class NumberBox : UserControl
    {
        private readonly Ui _ui;
        private readonly TextBox _text;
        private readonly Timer _repeat = new Timer();
        private int _value;
        private bool _silent;
        private int _hover, _pressed; // -1 the minus, +1 the plus, 0 neither

        public int Minimum { get; }
        public int Maximum { get; }
        public int Step { get; }

        /// <summary>
        /// Optional: how −/+ (and the arrow keys and wheel) step, given the value and the direction (+1/−1), for steps
        /// that aren't even (e.g. by 1 up to 10, then by 5). Null: by <see cref="Step"/>. Typing takes any value.
        /// </summary>
        public Func<int, int, int> StepRule { get; set; }

        /// <summary>One step up (+1) or down (−1).</summary>
        private void StepBy(int direction) =>
            Value = StepRule != null ? StepRule(_value, direction) : _value + direction * Step;
        public string Suffix { get; }
        public int Decimals { get; }
        public event Action<int> ValueChanged;

        /// <param name="decimals">Shows value / 10^decimals, e.g. 724 with 1 decimal and " cm" reads "72.4 cm".</param>
        public NumberBox(Ui ui, int min, int max, int value, int step = 1, string suffix = "", int decimals = 0)
        {
            _ui = ui;
            Minimum = min; Maximum = max; Step = step; Suffix = suffix ?? ""; Decimals = Math.Max(0, decimals);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.StandardDoubleClick, false); // quick clicks all count
            BackColor = Theme.Bg;
            Margin = ui.P(0, 0, Ui.GapInline, 0);
            Size = ui.S(Suffix.Length > 0 ? (Decimals > 0 ? 128 : 124) : 100, Ui.RowHeight);

            _text = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Control,
                ForeColor = Theme.Text,
                TextAlign = HorizontalAlignment.Center,
                Font = ui.Text,
            };
            _text.Leave += (s, e) => { Commit(); Invalidate(); };
            _text.Enter += (s, e) => Invalidate();
            _text.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { Commit(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Up) { StepBy(1); e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { StepBy(-1); e.Handled = true; }
            };
            _text.MouseWheel += (s, e) => StepBy(e.Delta > 0 ? 1 : -1);
            Controls.Add(_text);

            _repeat.Tick += (s, e) =>
            {
                _repeat.Interval = 70;
                if (_pressed != 0) StepBy(_pressed);
            };

            _value = Clamp(value);
            ShowValue();
        }

        public int Value
        {
            get => _value;
            set
            {
                int v = Clamp(value);
                if (v == _value) { ShowValue(); return; }
                _value = v;
                ShowValue();
                Invalidate(); // the − or + may have reached its limit
                if (!_silent) ValueChanged?.Invoke(_value);
            }
        }

        /// <summary>Sets the value without raising ValueChanged.</summary>
        public void SetSilently(int v)
        {
            _silent = true;
            try { Value = v; } finally { _silent = false; }
        }

        private int ButtonWidth => ClientSize.Height;

        private int HitTest(Point p) => p.X < ButtonWidth ? -1 : p.X >= ClientSize.Width - ButtonWidth ? 1 : 0;

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_text == null) return;
            int h = ClientSize.Height, bw = ButtonWidth, th = _text.PreferredHeight;
            _text.SetBounds(bw + 2, Math.Max(0, (h - th) / 2 + TextMetrics.CenterOffset(_text.Font)), Math.Max(1, ClientSize.Width - 2 * bw - 4), th);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitTest(e.Location);
            Cursor = hit != 0 ? Cursors.Hand : Cursors.Default;
            if (hit != _hover) { _hover = hit; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != 0) { _hover = 0; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            if (hit == 0) { _text.Focus(); return; }
            Commit();
            _pressed = hit;
            Invalidate();
            StepBy(hit);
            _repeat.Interval = 450;
            _repeat.Start();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            StopRepeat();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            StopRepeat();
        }

        private void StopRepeat()
        {
            _repeat.Stop();
            if (_pressed != 0) { _pressed = 0; Invalidate(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            StepBy(e.Delta > 0 ? 1 : -1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = ClientSize.Width, h = ClientSize.Height, bw = ButtonWidth;
            using (var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, w - 1.5f, h - 1.5f), _ui.S(Ui.Radius)))
            {
                using (var b = new SolidBrush(Theme.Control)) g.FillPath(b, path);
                var state = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                PaintButton(g, new RectangleF(0, 0, bw, h), -1);
                PaintButton(g, new RectangleF(w - bw, 0, bw, h), 1);
                g.Restore(state);
                using (var pen = new Pen(_text.Focused ? Theme.Muted : Theme.Border)) g.DrawPath(pen, path);
            }
        }

        private void PaintButton(Graphics g, RectangleF r, int which)
        {
            bool atLimit = which < 0 ? _value <= Minimum : _value >= Maximum;
            bool pressed = _pressed == which && !atLimit, hover = _hover == which && !atLimit;
            Color fill = pressed ? Theme.Accent : hover ? Theme.Border : Theme.ControlHover;
            Color ink = atLimit ? Theme.Dim : pressed ? Theme.Bg : hover ? Theme.AccentHover : Theme.Text;
            using (var b = new SolidBrush(fill)) g.FillRectangle(b, r);
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, arm = (float)Math.Round(r.Height * 0.13f);
            using (var pen = new Pen(ink, Math.Max(1.25f, 1.5f * _ui.Scale)))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - arm, cy, cx + arm, cy);
                if (which > 0) g.DrawLine(pen, cx, cy - arm, cx, cy + arm);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _repeat.Dispose();
            base.Dispose(disposing);
        }

        private void Commit()
        {
            if (Decimals > 0)
            {
                // Either decimal separator works ("72.4" or "72,4").
                string num = new string(Array.FindAll(_text.Text.ToCharArray(), ch => char.IsDigit(ch) || ch == '.' || ch == ',')).Replace(',', '.');
                if (double.TryParse(num, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double d))
                    Value = (int)Math.Round(d * Math.Pow(10, Decimals));
                else ShowValue();
                return;
            }
            string t = _text.Text.Trim().Replace('−', '-');
            bool negative = t.StartsWith("-", StringComparison.Ordinal);
            string digits = new string(Array.FindAll(t.ToCharArray(), char.IsDigit));
            if (digits.Length > 0 && digits.Length < 9 && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int v))
                Value = negative ? -v : v;
            else ShowValue();
        }

        private void ShowValue() => _text.Text = (Decimals > 0
            ? (_value / Math.Pow(10, Decimals)).ToString("F" + Decimals, CultureInfo.CurrentCulture)
            : _value < 0 ? "−" + (-_value) : _value.ToString(CultureInfo.InvariantCulture)) + Suffix;

        private int Clamp(int v) => v < Minimum ? Minimum : v > Maximum ? Maximum : v;
    }

    /// <summary>
    /// Wrapped text with a real line height (<see cref="Ui.LineSpacing"/> × the font size), which a Label can't do.
    /// Sizes itself to its text, up to its maximum width.
    /// </summary>
    internal sealed class TextBlock : Control
    {
        private const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        private readonly int _maxWidth, _fixedWidth, _minHeight;
        private readonly float _spacing;
        private readonly List<string> _lines = new List<string>();

        /// <param name="maxWidth">Where lines wrap.</param>
        /// <param name="fixedWidth">A set width instead of the text's (0: the text's), e.g. for a column of field names.</param>
        /// <param name="minHeight">At least this tall, the text centred vertically: to sit level with a row of controls.</param>
        /// <param name="spacing">Line height as a multiple of the font size.</param>
        public TextBlock(int maxWidth, int fixedWidth = 0, int minHeight = 0, float spacing = Ui.LineSpacing)
        {
            _maxWidth = Math.Max(1, maxWidth);
            _fixedWidth = fixedWidth;
            _minHeight = minHeight;
            _spacing = spacing;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = Theme.Bg;
            AccessibleRole = AccessibleRole.StaticText;
        }

        private int LineHeight => (int)Math.Round(Font.Size * _spacing); // the app's fonts are pixel-sized

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Reflow(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Reflow(); }

        private void Reflow()
        {
            AccessibleName = Text;
            _lines.Clear();
            int widest = 0;
            foreach (string para in (Text ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                string line = "";
                foreach (string word in para.Split(' '))
                {
                    string next = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && Measure(next) > _maxWidth)
                    {
                        widest = Math.Max(widest, Measure(line));
                        _lines.Add(line);
                        line = word;
                    }
                    else line = next;
                }
                widest = Math.Max(widest, Measure(line));
                _lines.Add(line);
            }
            Size = new Size(_fixedWidth > 0 ? _fixedWidth : Math.Min(_maxWidth, widest + 1), Math.Max(_minHeight, _lines.Count * LineHeight));
            Invalidate();
        }

        private int Measure(string s) => s.Length == 0 ? 0 : TextRenderer.MeasureText(s, Font, Size.Empty, Flags).Width;

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            int lh = LineHeight, pad = (lh - Font.Height) / 2;
            if (_minHeight > _lines.Count * lh) // centred in a row: level with the text inside the row's boxes
                pad += (Height - _lines.Count * lh) / 2 + TextMetrics.CenterOffset(Font);
            for (int i = 0; i < _lines.Count; i++)
                TextRenderer.DrawText(e.Graphics, _lines[i], Font, new Point(0, i * lh + pad), ForeColor, Flags);
        }
    }

    /// <summary>
    /// A button drawn as a rounded box: plain (control fill and outline), accent (filled in the theme colour), or a
    /// sidebar item (no outline; filled when selected or hovered, never just outlined). A sidebar item that becomes
    /// selected glows in the accent for a moment.
    /// </summary>
    internal sealed class RoundButton : Button
    {
        private const int GlowMs = 900;
        private readonly Ui _ui;
        private bool _hover, _down, _accent, _selected;
        private Timer _glowTimer;
        private int _glowStart;
        private float _glow; // 1 just selected, fading to 0

        public RoundButton(Ui ui)
        {
            _ui = ui;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
        }

        /// <summary>The colour around the rounded corners.</summary>
        public Color Backdrop { get; set; } = Theme.Bg;

        /// <summary>
        /// Optional: the parent's background picture (e.g. the sidebar's watermark), drawn behind this button at its
        /// place, so the button shows it around its corners and, for an unselected sidebar item, all over.
        /// </summary>
        public Image BackdropImage { get; set; }

        /// <summary>A sidebar item rather than a button.</summary>
        public bool Nav { get; set; }

        public bool Accent { get => _accent; set { _accent = value; Invalidate(); } }

        /// <summary>Sidebar items: the page shown.</summary>
        public bool Selected
        {
            get => _selected;
            set
            {
                // Only when picked while the window is up: not as it opens or is rebuilt.
                if (value && !_selected && Nav && IsHandleCreated && Visible) StartGlow();
                else if (!value && _glow > 0) { _glowTimer?.Stop(); _glow = 0; } // left before it faded
                _selected = value;
                Invalidate();
            }
        }

        private void StartGlow()
        {
            if (_glowTimer == null)
            {
                _glowTimer = new Timer { Interval = 15 };
                _glowTimer.Tick += (s, e) =>
                {
                    float t = Math.Min(1f, (Environment.TickCount - _glowStart) / (float)GlowMs);
                    _glow = (1 - t) * (1 - t); // eases out
                    if (t >= 1) { _glow = 0; _glowTimer.Stop(); }
                    Invalidate();
                };
            }
            _glowStart = Environment.TickCount;
            _glow = 1;
            _glowTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _glowTimer?.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { _hover = _down = false; base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Backdrop);
            if (BackdropImage != null) g.DrawImageUnscaled(BackdropImage, -Left, -Top);
            Color fill, border, ink;
            if (Nav)
            {
                fill = _selected ? Theme.Control : _hover ? Theme.ControlHover : BackdropImage != null ? Color.Empty : Backdrop;
                border = fill;
                ink = _selected || _hover ? Theme.Text : Theme.Muted;
            }
            else if (!Enabled)
            {
                fill = Theme.Control; border = Theme.Border; ink = Theme.Dim;
            }
            else if (_accent)
            {
                fill = _hover || _down ? Theme.AccentHover : Theme.Accent; border = fill; ink = Theme.Bg;
            }
            else
            {
                fill = _down ? Theme.Border : _hover ? Theme.ControlHover : Theme.Control;
                border = _hover ? Theme.Muted : Theme.Border;
                ink = Theme.Text;
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (Nav && _glow > 0) fill = Theme.Blend(fill, Theme.Accent, 0.06f * _glow);
            using (var path = Theme.RoundedRect(r, _ui.S(Ui.Radius)))
            {
                if (fill != Color.Empty) using (var b = new SolidBrush(fill)) g.FillPath(b, path); // Empty: the backdrop shows through
                if (border != fill) using (var pen = new Pen(border)) g.DrawPath(pen, path);
            }
            if (Nav && _glow > 0)
            {
                // A faint accent halo just inside the edge: a few strokes, fainter further in.
                for (int i = 0; i < 3; i++)
                {
                    float inset = 0.5f + i * Math.Max(1f, _ui.Scale);
                    int alpha = (int)(35 * _glow * (1 - i / 3f));
                    using (var ring = Theme.RoundedRect(RectangleF.Inflate(r, -inset, -inset), Math.Max(1, _ui.S(Ui.Radius) - inset)))
                    using (var pen = new Pen(Color.FromArgb(alpha, Theme.Accent), Math.Max(1f, _ui.Scale)))
                        g.DrawPath(pen, ring);
                }
            }
            if (Focused && ShowFocusCues && !Nav)
            {
                using (var inner = Theme.RoundedRect(RectangleF.Inflate(r, -2.5f, -2.5f), Math.Max(1, _ui.S(Ui.Radius) - 2)))
                using (var pen = new Pen(_accent ? Theme.Bg : Theme.Muted) { DashStyle = DashStyle.Dot })
                    g.DrawPath(pen, inner);
            }
            if (Nav && _selected)
            {
                float bw = Math.Max(3f, _ui.S(3));
                using (var b = new SolidBrush(Theme.Accent))
                using (var bar = Theme.RoundedRect(new RectangleF(_ui.S(6), Height * 0.28f, bw, Height * 0.44f), bw / 2f))
                    g.FillPath(b, bar);
            }
            g.SmoothingMode = SmoothingMode.None;

            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
                        (Nav ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Padding.Left, TextMetrics.CenterOffset(Font), Width - Padding.Horizontal, Height), ink, flags);
        }
    }

    /// <summary>
    /// Optical centring. GDI centres a line's box, which keeps room for accents above the capitals, so text in a box
    /// sits low. <see cref="CenterOffset"/> is what to add to its y so the capitals and lowercase sit in the middle.
    /// </summary>
    internal static class TextMetrics
    {
        private static readonly Dictionary<string, int> Offsets = new Dictionary<string, int>();

        /// <summary>
        /// The font's em in pixels as GDI draws it. A point-sized font (the menus') is converted at the system DPI,
        /// as <see cref="Font.Height"/> and GDI do, which isn't 96 when the main screen is scaled.
        /// </summary>
        public static float EmPixels(Font f) => f.Unit == GraphicsUnit.Pixel ? f.Size : f.SizeInPoints * SystemDpi / 72f;

        private static float _systemDpi;
        private static float SystemDpi
        {
            get
            {
                if (_systemDpi <= 0)
                    using (var g = Graphics.FromHwnd(IntPtr.Zero)) _systemDpi = g.DpiY;
                return _systemDpi;
            }
        }

        public static int CenterOffset(Font f)
        {
            string key = f.Name + "|" + f.Style + "|" + EmPixels(f).ToString(CultureInfo.InvariantCulture);
            if (Offsets.TryGetValue(key, out int v)) return v;
            // AddString puts the top of the line box at y = 0, as GDI does.
            float Middle(string s)
            {
                using (var path = new GraphicsPath())
                {
                    path.AddString(s, f.FontFamily, (int)f.Style, EmPixels(f), PointF.Empty, StringFormat.GenericTypographic);
                    var b = path.GetBounds();
                    return b.Top + b.Height / 2f;
                }
            }
            float ink = (Middle("H") + Middle("x")) / 2f; // between the capitals' middle and the lowercase's
            v = (int)Math.Round(f.Height / 2f - ink);
            Offsets[key] = v;
            return v;
        }
    }

    /// <summary>
    /// A drop-down in the app's style: a rounded box with a chevron; its list opens as a continuation of the box
    /// (box and list share one outline, the list's corners rounded at the bottom). Keys: ↑/↓ change the choice,
    /// Space, Enter, F4 or Alt+↓ open the list.
    /// </summary>
    internal sealed class DropDown : Control
    {
        private const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                                              TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        private readonly Ui _ui;
        private int _selected = -1;
        private bool _hover, _open;
        private DateTime _closedAt;
        private ToolStripDropDown _popup;

        public List<string> Items { get; } = new List<string>();
        public event EventHandler SelectedIndexChanged;

        /// <summary>Raised just before the list opens (e.g. to fetch what it should list).</summary>
        public event EventHandler Opening;

        public bool IsOpen => _open;

        /// <summary>Optionally gives each item in the open list its own font (e.g. a font picker); null: the box's font.</summary>
        public Func<int, Font> ItemFont { get; set; }

        /// <summary>The open list shows at most this many items and scrolls the rest (0: all).</summary>
        public int MaxVisibleItems { get; set; } = 12;

        private int VisibleCount => MaxVisibleItems > 0 ? Math.Min(Items.Count, MaxVisibleItems) : Items.Count;

        /// <summary>
        /// The items changed while the list is open: open it again so it fits them. Not a new opening:
        /// <see cref="Opening"/> isn't raised (it may be what changed the items, which would loop).
        /// </summary>
        public void Reopen()
        {
            if (!_open) return;
            _popup?.Close();
            Open(raiseOpening: false);
        }

        public DropDown(Ui ui)
        {
            _ui = ui;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
            AccessibleRole = AccessibleRole.ComboBox;
        }

        public int SelectedIndex
        {
            get => _selected;
            set
            {
                int v = Math.Max(-1, Math.Min(Items.Count - 1, value));
                if (v == _selected) return;
                _selected = v;
                AccessibleName = v >= 0 ? Items[v] : null;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private int TextLeft => _ui.S(14);
        private int ItemHeight => _ui.S(Ui.RowHeight);
        private int ListPad => _ui.S(4);

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            // A click on the box while the list is open closes it (the list closes itself on that click first).
            if (_open || (DateTime.UtcNow - _closedAt).TotalMilliseconds < 250) return;
            Open();
        }

        protected override bool IsInputKey(Keys keyData) =>
            (keyData & Keys.KeyCode) == Keys.Up || (keyData & Keys.KeyCode) == Keys.Down || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.F4 || e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || (e.Alt && e.KeyCode == Keys.Down)) Open();
            else if (e.KeyCode == Keys.Down) SelectedIndex = Math.Min(Items.Count - 1, _selected + 1);
            else if (e.KeyCode == Keys.Up) SelectedIndex = Math.Max(0, _selected - 1);
            else return;
            e.Handled = true;
        }

        private void Open(bool raiseOpening = true)
        {
            if (raiseOpening) Opening?.Invoke(this, EventArgs.Empty);
            if (Items.Count == 0 || IsDisposed) return;
            _popup?.Dispose();
            var list = new ItemList(this) { Size = new Size(Width, VisibleCount * ItemHeight + 2 * ListPad) };
            var host = new ToolStripControlHost(list) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty, Size = list.Size };
            _popup = new ToolStripDropDown { AutoSize = false, Padding = Padding.Empty, Margin = Padding.Empty, DropShadowEnabled = false };
            _popup.Items.Add(host);
            _popup.Size = list.Size;
            using (var path = Theme.RoundedRect(new RectangleF(0, 0, list.Width, list.Height), _ui.S(Ui.Radius), false, true))
                _popup.Region = new Region(path);
            _popup.Closed += (s, e) => { _open = false; _closedAt = DateTime.UtcNow; Invalidate(); };
            _open = true;
            Invalidate();
            _popup.Show(this, new Point(0, Height));
            list.Focus();
        }

        /// <summary>Developer screenshots: the box with its list open, drawn off-screen (no popup is shown).</summary>
        internal Bitmap RenderOpen()
        {
            using (var list = new ItemList(this) { Size = new Size(Width, VisibleCount * ItemHeight + 2 * ListPad) })
            {
                var bmp = new Bitmap(Width, Height + list.Height);
                _open = true;
                try
                {
                    using (var box = new Bitmap(Width, Height))
                    using (var items = new Bitmap(list.Width, list.Height))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        DrawToBitmap(box, new Rectangle(Point.Empty, box.Size));
                        list.DrawToBitmap(items, new Rectangle(Point.Empty, items.Size));
                        g.Clear(Theme.Bg);
                        g.DrawImage(box, 0, 0);
                        using (var path = Theme.RoundedRect(new RectangleF(0, 0, list.Width, list.Height), _ui.S(Ui.Radius), false, true))
                        using (var clip = new Region(path))
                        {
                            clip.Translate(0, Height);
                            g.Clip = clip;
                            g.DrawImage(items, 0, Height);
                        }
                    }
                }
                finally { _open = false; }
                return bmp;
            }
        }

        private void Choose(int index)
        {
            _popup?.Close();
            Focus();
            if (index >= 0) SelectedIndex = index;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - (_open ? 0.5f : 1.5f));
            using (var path = Theme.RoundedRect(r, _ui.S(Ui.Radius), true, !_open))
            {
                using (var b = new SolidBrush(_hover && !_open ? Theme.ControlHover : Theme.Control)) g.FillPath(b, path);
                using (var pen = new Pen(_open || Focused || _hover ? Theme.Muted : Theme.Border)) g.DrawPath(pen, path);
            }
            if (_open) // where the list joins on
                using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, _ui.S(8), Height - 1, Width - _ui.S(8), Height - 1);

            float cx = Width - _ui.S(18), cy = Height / 2f, s = _ui.S(4);
            using (var pen = new Pen(Theme.Muted, Math.Max(1.5f, 1.5f * _ui.Scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                float d = _open ? -s / 2 : s / 2;
                g.DrawLines(pen, new[] { new PointF(cx - s, cy - d), new PointF(cx, cy + d), new PointF(cx + s, cy - d) });
            }
            g.SmoothingMode = SmoothingMode.None;

            if (_selected >= 0)
                TextRenderer.DrawText(g, Items[_selected], Font,
                    new Rectangle(TextLeft, TextMetrics.CenterOffset(Font), Width - TextLeft - _ui.S(36), Height), Theme.Text, Flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _popup?.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>The open list, under the box. Longer than <see cref="MaxVisibleItems"/>, it scrolls (wheel, keys, thumb).</summary>
        private sealed class ItemList : Control
        {
            private readonly DropDown _owner;
            private int _hot, _top;
            private int _dragFrom = -1, _dragTop; // dragging the scroll thumb: where it started

            public ItemList(DropDown owner)
            {
                _owner = owner;
                _hot = owner._selected;
                Font = owner.Font;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                Cursor = Cursors.Hand;
                AccessibleRole = AccessibleRole.List;
                // The chosen item in the middle of the list, as far as the ends allow.
                _top = Clamp(_hot - _owner.VisibleCount / 2);
            }

            private int Count => _owner.Items.Count;
            private int Shown => _owner.VisibleCount;
            private bool Scrolls => Count > Shown;
            private int BarWidth => Scrolls ? _owner._ui.S(10) : 0;
            private int Clamp(int top) => Math.Max(0, Math.Min(Count - Shown, top));

            private void ScrollTo(int top)
            {
                top = Clamp(top);
                if (top != _top) { _top = top; Invalidate(); }
            }

            private void EnsureVisible(int i)
            {
                if (i < _top) ScrollTo(i);
                else if (i >= _top + Shown) ScrollTo(i - Shown + 1);
            }

            /// <summary>The scroll thumb, in the bar along the right edge.</summary>
            private RectangleF Thumb()
            {
                int pad = _owner.ListPad;
                float track = Height - 2 * pad, h = Math.Max(_owner._ui.S(24), track * Shown / Count);
                float y = pad + (track - h) * _top / Math.Max(1, Count - Shown);
                return new RectangleF(Width - pad - BarWidth + _owner._ui.S(3), y, BarWidth - _owner._ui.S(5), h);
            }

            private int IndexAt(Point p)
            {
                if (p.X >= Width - _owner.ListPad - BarWidth) return -1;
                int i = (p.Y - _owner.ListPad) / _owner.ItemHeight;
                return p.Y < _owner.ListPad || i < 0 || i >= Shown ? -1 : _top + i;
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (!Scrolls || e.Button != MouseButtons.Left || e.X < Width - _owner.ListPad - BarWidth) return;
                var thumb = Thumb();
                if (e.Y < thumb.Top) ScrollTo(_top - Shown);
                else if (e.Y > thumb.Bottom) ScrollTo(_top + Shown);
                else { _dragFrom = e.Y; _dragTop = _top; }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (_dragFrom >= 0)
                {
                    float track = Height - 2 * _owner.ListPad - Thumb().Height;
                    ScrollTo(_dragTop + (int)Math.Round((e.Y - _dragFrom) * (Count - Shown) / Math.Max(1f, track)));
                    return;
                }
                int i = IndexAt(e.Location);
                if (i >= 0 && i != _hot) { _hot = i; Invalidate(); }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (_dragFrom >= 0) { _dragFrom = -1; return; }
                if (e.Button == MouseButtons.Left && IndexAt(e.Location) is int i && i >= 0) _owner.Choose(i);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                ScrollTo(_top - Math.Sign(e.Delta) * 3);
                int i = IndexAt(PointToClient(MousePosition));
                if (i >= 0) _hot = i;
                Invalidate();
            }

            protected override bool IsInputKey(Keys keyData)
            {
                var k = keyData & Keys.KeyCode;
                return k == Keys.Up || k == Keys.Down || k == Keys.Enter || k == Keys.PageUp || k == Keys.PageDown ||
                       k == Keys.Home || k == Keys.End || base.IsInputKey(keyData);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                int last = Count - 1;
                switch (e.KeyCode)
                {
                    case Keys.Down: _hot = Math.Min(last, _hot + 1); break;
                    case Keys.Up: _hot = Math.Max(0, _hot - 1); break;
                    case Keys.PageDown: _hot = Math.Min(last, _hot + Shown); break;
                    case Keys.PageUp: _hot = Math.Max(0, _hot - Shown); break;
                    case Keys.Home: _hot = 0; break;
                    case Keys.End: _hot = last; break;
                    case Keys.Enter:
                    case Keys.Space: _owner.Choose(_hot); e.Handled = true; return;
                    case Keys.Escape: _owner.Choose(-1); e.Handled = true; return;
                    default: return;
                }
                EnsureVisible(_hot);
                Invalidate();
                e.Handled = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var ui = _owner._ui;
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new RectangleF(0.5f, -1f, Width - 1.5f, Height + 0.5f);
                using (var path = Theme.RoundedRect(r, ui.S(Ui.Radius), false, true))
                {
                    using (var b = new SolidBrush(Theme.Control)) g.FillPath(b, path);
                    using (var pen = new Pen(Theme.Muted)) g.DrawPath(pen, path);
                }
                int ih = _owner.ItemHeight, pad = _owner.ListPad, right = Width - pad - BarWidth;
                for (int row = 0; row < Shown; row++)
                {
                    int i = _top + row;
                    var item = new RectangleF(pad, pad + row * ih, right - pad, ih);
                    if (i == _hot)
                        using (var hot = Theme.RoundedRect(item, ui.S(4)))
                        using (var b = new SolidBrush(Theme.ControlHover)) g.FillPath(b, hot);
                    if (i == _owner._selected)
                    {
                        float bw = Math.Max(3f, ui.S(3));
                        using (var bar = Theme.RoundedRect(new RectangleF(pad + ui.S(3), item.Y + ih * 0.3f, bw, ih * 0.4f), bw / 2f))
                        using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, bar);
                    }
                }
                if (Scrolls)
                {
                    var thumb = Thumb();
                    using (var path = Theme.RoundedRect(thumb, thumb.Width / 2f))
                    using (var b = new SolidBrush(_dragFrom >= 0 ? Theme.Muted : Theme.Border)) g.FillPath(b, path);
                }
                g.SmoothingMode = SmoothingMode.None;
                for (int row = 0; row < Shown; row++)
                {
                    int i = _top + row;
                    var font = _owner.ItemFont?.Invoke(i) ?? Font;
                    TextRenderer.DrawText(g, _owner.Items[i], font,
                        new Rectangle(_owner.TextLeft, pad + row * ih + TextMetrics.CenterOffset(font), right - _owner.TextLeft, ih),
                        i == _owner._selected || i == _hot ? Theme.Text : Theme.Muted, Flags);
                }
            }
        }
    }

    /// <summary>
    /// A small ⓘ. Hovering over it shows its explanation in an <see cref="InfoBubble"/> inside the window.
    /// </summary>
    internal sealed class InfoIcon : Control
    {
        private readonly Ui _ui;
        private readonly string _text;
        private bool _hover;

        public InfoIcon(Ui ui, string text, int height)
        {
            _ui = ui; _text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Bg;
            Size = new Size(ui.S(22), height);
            Margin = Padding.Empty;
            AccessibleRole = AccessibleRole.HelpBalloon;
            AccessibleName = "More information";
            AccessibleDescription = text;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
            InfoBubble.For(FindForm(), _ui)?.ShowFor(this, _text);
        }

        /// <summary>Developer screenshots: shows the bubble as a hover would.</summary>
        internal void ShowBubble() => InfoBubble.For(FindForm(), _ui)?.ShowFor(this, _text);

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
            InfoBubble.HideFor(FindForm(), this);
        }

        protected override void Dispose(bool disposing)
        {
            // Gone with its page (the mouse never "left"): take its bubble away too.
            if (disposing) InfoBubble.HideFor(FindForm(), this);
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float d = _ui.S(16), x = (Width - d) / 2f, y = (Height - d) / 2f, w = Math.Max(1.2f, 1.2f * _ui.Scale);
            var ink = _hover ? Theme.Accent : Theme.Muted;
            using (var pen = new Pen(ink, w)) g.DrawEllipse(pen, x, y, d, d);
            float cx = x + d / 2f;
            using (var b = new SolidBrush(ink))
            {
                float dot = Math.Max(2f, 1.9f * _ui.Scale);
                g.FillEllipse(b, cx - dot / 2f, y + d * 0.24f, dot, dot);
            }
            using (var pen = new Pen(ink, Math.Max(1.5f, 1.6f * _ui.Scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, cx, y + d * 0.45f, cx, y + d * 0.74f);
        }
    }

    /// <summary>
    /// The explanation of an <see cref="InfoIcon"/>: a rounded box drawn inside the window, on top of everything,
    /// beside the icon and kept within the window's edges. One per window, made when first needed.
    /// </summary>
    internal sealed class InfoBubble : Control
    {
        private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.NoPadding;
        private readonly Ui _ui;
        private Control _owner;

        private InfoBubble(Ui ui)
        {
            _ui = ui;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            Font = ui.Small;
            Visible = false;
        }

        public static InfoBubble For(Form form, Ui ui)
        {
            if (form == null || form.IsDisposed) return null;
            foreach (Control c in form.Controls)
                if (c is InfoBubble b && !b.IsDisposed && b._ui == ui) return b;
            var bubble = new InfoBubble(ui);
            form.Controls.Add(bubble);
            return bubble;
        }

        public static void HideFor(Form form, Control owner)
        {
            if (form == null || form.IsDisposed) return;
            foreach (Control c in form.Controls)
                if (c is InfoBubble b && b._owner == owner) { b._owner = null; b.Visible = false; }
        }

        public static void HideAll(Form form)
        {
            if (form == null) return;
            foreach (Control c in form.Controls)
                if (c is InfoBubble b) { b._owner = null; b.Visible = false; }
        }

        private int Pad => _ui.S(10);

        public void ShowFor(Control icon, string text)
        {
            var form = Parent;
            if (form == null) return;
            _owner = icon;
            Text = text;
            int margin = _ui.S(8), maxText = Math.Min(_ui.S(360), form.ClientSize.Width - 2 * margin - 2 * Pad);
            var t = TextRenderer.MeasureText(text, Font, new Size(maxText, int.MaxValue), Flags);
            var size = new Size(t.Width + 2 * Pad, t.Height + 2 * Pad);

            // Below the icon, starting at it; above it if there's no room below; always inside the window.
            var at = form.PointToClient(icon.Parent.PointToScreen(icon.Location));
            int x = Math.Max(margin, Math.Min(at.X, form.ClientSize.Width - size.Width - margin));
            int y = at.Y + icon.Height + _ui.S(4);
            if (y + size.Height > form.ClientSize.Height - margin) y = at.Y - size.Height - _ui.S(4);
            y = Math.Max(margin, y);

            Bounds = new Rectangle(new Point(x, y), size);
            using (var path = Theme.RoundedRect(new RectangleF(0, 0, size.Width, size.Height), _ui.S(Ui.Radius)))
            {
                var old = Region;
                Region = new Region(path);
                old?.Dispose();
            }
            Visible = true;
            BringToFront();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), _ui.S(Ui.Radius)))
            using (var pen = new Pen(Theme.Muted))
                g.DrawPath(pen, path);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Pad, Pad, Width - 2 * Pad, Height - 2 * Pad), Theme.Text, Flags);
        }
    }
    /// <summary>
    /// A one-line text input in the app's style: a rounded box (like <see cref="NumberBox"/>) around a borderless
    /// TextBox, its outline lighter while typing. Text, TextChanged and focus pass through to the inner box.
    /// </summary>
    internal sealed class TextInput : Control
    {
        private readonly Ui _ui;
        private readonly TextBox _box;

        public TextInput(Ui ui, string text, int width)
        {
            _ui = ui;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Bg;
            Margin = ui.P(0, 0, Ui.GapInline, 0);
            Size = new Size(width, ui.S(Ui.RowHeight));
            Cursor = Cursors.IBeam;
            _box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Control,
                ForeColor = Theme.Text,
                Font = ui.Text,
                Text = text ?? "",
            };
            _box.TextChanged += (s, e) => OnTextChanged(e);
            _box.Enter += (s, e) => Invalidate();
            _box.Leave += (s, e) => Invalidate();
            Controls.Add(_box);
        }

        /// <summary>The TextBox inside, e.g. for its keyboard events.</summary>
        public TextBox Box => _box;

        public override string Text { get => _box?.Text ?? ""; set { if (_box != null) _box.Text = value; } }

        public HorizontalAlignment TextAlign { get => _box.TextAlign; set => _box.TextAlign = value; }

        public new bool Focus() => _box.Focus();

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _box.Focus();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_box == null) return;
            int pad = _ui.S(10), th = _box.PreferredHeight;
            _box.SetBounds(pad, Math.Max(0, (ClientSize.Height - th) / 2 + TextMetrics.CenterOffset(_box.Font)),
                Math.Max(1, ClientSize.Width - 2 * pad), th);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), _ui.S(Ui.Radius)))
            {
                using (var b = new SolidBrush(Theme.Control)) g.FillPath(b, path);
                using (var pen = new Pen(_box.Focused ? Theme.Muted : Theme.Border)) g.DrawPath(pen, path);
            }
        }
    }
}
