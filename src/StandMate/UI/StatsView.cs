using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using StandMate.Core;

namespace StandMate.UI
{
    /// <summary>
    /// The Stats page's month: a header (‹ month › and the legend), a calendar whose days are deeper in the accent the
    /// more of them you stood, the picked day's numbers beside it, and that day's timeline underneath (when you sat,
    /// stood, took a break or were away). Click a day, or use the arrow keys, to pick it. Updates as StandMate records.
    /// </summary>
    internal sealed class StatsView : Control
    {
        private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");
        private const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        // Layout, px at 96 DPI.
        private const int HeaderH = 32, Arrow = 28, CalTop = HeaderH + Ui.GapRow, WeekdayH = 18;
        private const int Cell = 40, CellGap = 5, PanelGap = Ui.GapGroup, TimelineGap = Ui.GapGroup;
        private const int BarH = 30, TickGap = 6;

        private readonly Ui _ui;
        private readonly StatsRecorder _stats;
        private DateTime _month, _selected;
        private int _hoverCell = -1, _hoverArrow; // arrow: -1 previous, 1 next
        private readonly Dictionary<DateTime, DayTotals> _totals = new Dictionary<DateTime, DayTotals>();

        public StatsView(Ui ui, StatsRecorder stats, int width)
        {
            _ui = ui;
            _stats = stats;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Bg;
            Margin = Padding.Empty;
            AccessibleRole = AccessibleRole.Table;
            AccessibleName = "Stats calendar";
            _selected = Today;
            _month = FirstOfMonth(_selected);
            Size = new Size(ui.S(width), 1);
            Relayout();
            _stats.Changed += OnRecorded;
        }

        private DateTime Today => _stats.Store.LocalDay(DateTime.UtcNow);
        private static DateTime FirstOfMonth(DateTime d) => new DateTime(d.Year, d.Month, 1);

        private void OnRecorded()
        {
            if (IsDisposed) return;
            _totals.Clear();
            if (_selected > Today) _selected = Today;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _stats.Changed -= OnRecorded;
            base.Dispose(disposing);
        }

        private DayTotals TotalsOf(DateTime day)
        {
            if (!_totals.TryGetValue(day, out var t)) _totals[day] = t = _stats.Store.Totals(day);
            return t;
        }

        // ---------------- layout ----------------

        /// <summary>Monday-first: how many days of the previous month the first week shows.</summary>
        private int Lead => ((int)_month.DayOfWeek + 6) % 7;
        private int Weeks => (Lead + DateTime.DaysInMonth(_month.Year, _month.Month) + 6) / 7;

        private int GridTop => _ui.S(CalTop + WeekdayH + Ui.GapTight);
        private int GridBottom => GridTop + Weeks * _ui.S(Cell) + (Weeks - 1) * _ui.S(CellGap);
        private int GridWidth => 7 * _ui.S(Cell) + 6 * _ui.S(CellGap);
        private int BarTop => Math.Max(GridBottom, PanelRect.Bottom) + _ui.S(TimelineGap);

        private Rectangle PanelRect
        {
            get
            {
                int x = GridWidth + _ui.S(PanelGap);
                // The day, four activities and the standing share, then its bar.
                int h = _ui.S(16) * 2 + _ui.Semibold.Height + _ui.S(Ui.GapInline) + 5 * _ui.S(24) + _ui.S(Ui.GapTight) + _ui.S(8);
                return new Rectangle(x, _ui.S(CalTop), Width - x, h);
            }
        }

        private Rectangle CellRect(int index) // index into the grid, 0 = top left
        {
            int col = index % 7, row = index / 7;
            return new Rectangle(col * (_ui.S(Cell) + _ui.S(CellGap)), GridTop + row * (_ui.S(Cell) + _ui.S(CellGap)), _ui.S(Cell), _ui.S(Cell));
        }

        private DateTime DayAt(int index) => _month.AddDays(index - Lead);

        private Rectangle PrevRect => new Rectangle(0, (_ui.S(HeaderH) - _ui.S(Arrow)) / 2, _ui.S(Arrow), _ui.S(Arrow));

        private int MonthTextWidth => TextRenderer.MeasureText("September 0000", _ui.Section, Size.Empty, Flags).Width;

        private Rectangle NextRect => new Rectangle(PrevRect.Right + _ui.S(Ui.GapInline) * 2 + MonthTextWidth, PrevRect.Top, _ui.S(Arrow), _ui.S(Arrow));

        private bool CanGoBack => _stats.Store.FirstDay is DateTime first && FirstOfMonth(first) < _month;
        private bool CanGoForward => _month < FirstOfMonth(Today);

        private void Relayout()
        {
            int h = BarTop + _ui.S(BarH) + _ui.S(TickGap) + _ui.Small.Height + _ui.S(2);
            if (Height != h) Height = h;
            Invalidate();
        }

        // ---------------- input ----------------

        private void ShowMonth(DateTime month)
        {
            _month = FirstOfMonth(month);
            var today = Today;
            _selected = _month == FirstOfMonth(today) ? today : _month.AddMonths(1).AddDays(-1);
            _hoverCell = -1;
            Relayout();
        }

        /// <summary>Picks a day (not one still to come), showing its month.</summary>
        public void ShowDay(DateTime day) => Select(day.Date);

        private void Select(DateTime day)
        {
            if (day > Today) return;
            _selected = day;
            if (FirstOfMonth(day) != _month)
            {
                _month = FirstOfMonth(day);
                Relayout();
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int cell = -1, arrow = 0;
            if (PrevRect.Contains(e.Location) && CanGoBack) arrow = -1;
            else if (NextRect.Contains(e.Location) && CanGoForward) arrow = 1;
            else
                for (int i = 0; i < Weeks * 7; i++)
                    if (CellRect(i).Contains(e.Location) && DayAt(i).Month == _month.Month && DayAt(i) <= Today) { cell = i; break; }
            if (cell != _hoverCell || arrow != _hoverArrow)
            {
                _hoverCell = cell;
                _hoverArrow = arrow;
                Cursor = cell >= 0 || arrow != 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverCell = -1;
            _hoverArrow = 0;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (_hoverArrow == -1) ShowMonth(_month.AddMonths(-1));
            else if (_hoverArrow == 1) ShowMonth(_month.AddMonths(1));
            else if (_hoverCell >= 0) Select(DayAt(_hoverCell));
            OnMouseMove(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: return true;
                default: return base.IsInputKey(keyData);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Left: Select(_selected.AddDays(-1)); break;
                case Keys.Right: Select(_selected.AddDays(1)); break;
                case Keys.Up: Select(_selected.AddDays(-7)); break;
                case Keys.Down: Select(_selected.AddDays(7)); break;
                case Keys.PageUp: if (CanGoBack) ShowMonth(_month.AddMonths(-1)); break;
                case Keys.PageDown: if (CanGoForward) ShowMonth(_month.AddMonths(1)); break;
                default: return;
            }
            e.Handled = true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ---------------- colours ----------------

        private static Color StandColor => Theme.Accent;
        private static Color SitColor => Theme.Blend(Theme.Control, Theme.Accent, 0.34f);
        private static Color BreakColor => Theme.Blend(Theme.Control, Theme.Muted, 0.75f);

        /// <summary>Away is hatched: the track with faint diagonal lines, so it reads as "not at the desk".</summary>
        private void FillAway(Graphics g, RectangleF r)
        {
            using (var b = new SolidBrush(Theme.Control)) g.FillRectangle(b, r);
            var state = g.Save();
            g.SetClip(r, CombineMode.Intersect);
            float step = _ui.S(5);
            using (var pen = new Pen(Theme.Blend(Theme.Control, Theme.Muted, 0.55f), Math.Max(1f, _ui.Scale)))
                for (float x = r.Left - r.Height; x < r.Right; x += step)
                    g.DrawLine(pen, x, r.Bottom, x + r.Height, r.Top);
            g.Restore(state);
        }

        private void Fill(Graphics g, Activity what, RectangleF r)
        {
            if (what == Activity.Away) { FillAway(g, r); return; }
            var c = what == Activity.Stand ? StandColor : what == Activity.Sit ? SitColor : BreakColor;
            using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
        }

        /// <summary>A day's colour: deeper in the accent the larger its standing share (10 % or less faint, 50 % or more full).</summary>
        private static Color DayColor(double share) =>
            Theme.Blend(Theme.Control, Theme.Accent, 0.15f + 0.85f * (float)Math.Max(0, Math.Min(1, (share - 0.1) / 0.4)));

        /// <summary>Dark text on a light day, light text on a dark one.</summary>
        private static Color InkOn(Color fill) => fill.R * 0.299 + fill.G * 0.587 + fill.B * 0.114 > 140 ? Theme.Bg : Theme.Text;

        // ---------------- painting ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            var today = Today;
            PaintHeader(g);
            PaintCalendar(g, today);
            PaintPanel(g, TotalsOf(_selected));
            PaintTimeline(g, today);
        }

        private void PaintHeader(Graphics g)
        {
            PaintArrow(g, PrevRect, -1, CanGoBack);
            PaintArrow(g, NextRect, 1, CanGoForward);
            var month = _month.ToString("MMMM yyyy", En);
            int tx = PrevRect.Right + _ui.S(Ui.GapInline);
            TextRenderer.DrawText(g, month, _ui.Section, new Rectangle(tx, TextMetrics.CenterOffset(_ui.Section), MonthTextWidth, _ui.S(HeaderH)), Theme.Text,
                Flags | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

            // The legend, right-aligned.
            var items = new[] { (Activity.Stand, "立 Standing"), (Activity.Sit, "座 Sitting"), (Activity.Break, "休 Break"), (Activity.Away, "Away") };
            int sw = _ui.S(10), gap = _ui.S(6), between = _ui.S(Ui.GapRow);
            int x = Width;
            for (int i = items.Length - 1; i >= 0; i--)
            {
                int w = TextRenderer.MeasureText(g, items[i].Item2, _ui.Small, Size.Empty, Flags).Width;
                x -= w;
                int y = (_ui.S(HeaderH) - _ui.Small.Height) / 2;
                TextRenderer.DrawText(g, items[i].Item2, _ui.Small, new Point(x, y + TextMetrics.CenterOffset(_ui.Small)), Theme.Muted, Flags);
                x -= gap + sw;
                var r = new RectangleF(x, (_ui.S(HeaderH) - sw) / 2f, sw, sw);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.RoundedRect(r, _ui.S(3)))
                {
                    var state = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    Fill(g, items[i].Item1, RectangleF.Inflate(r, 1, 1));
                    g.Restore(state);
                }
                g.SmoothingMode = SmoothingMode.None;
                x -= between;
            }
        }

        private void PaintArrow(Graphics g, Rectangle r, int dir, bool enabled)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool hover = enabled && _hoverArrow == dir;
            if (hover)
                using (var path = Theme.RoundedRect(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), _ui.S(Ui.Radius)))
                using (var b = new SolidBrush(Theme.ControlHover))
                    g.FillPath(b, path);
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, a = _ui.S(4);
            using (var pen = new Pen(enabled ? (hover ? Theme.Text : Theme.Muted) : Theme.Border, Math.Max(1.5f, 1.6f * _ui.Scale)))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLines(pen, new[] { new PointF(cx - a * dir / 2f, cy - a), new PointF(cx + a * dir / 2f, cy), new PointF(cx - a * dir / 2f, cy + a) });
            }
            g.SmoothingMode = SmoothingMode.None;
        }

        private void PaintCalendar(Graphics g, DateTime today)
        {
            string[] names = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
            for (int c = 0; c < 7; c++)
            {
                var r = CellRect(c);
                TextRenderer.DrawText(g, names[c], _ui.Small, new Rectangle(r.X, _ui.S(CalTop), r.Width, _ui.S(WeekdayH)), Theme.Dim,
                    Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            var first = _stats.Store.FirstDay;
            float radius = _ui.S(Ui.Radius);
            for (int i = 0; i < Weeks * 7; i++)
            {
                var day = DayAt(i);
                if (day.Month != _month.Month) continue;
                var r = CellRect(i);
                var box = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                var t = day <= today ? TotalsOf(day) : null;
                Color ink = Theme.Text;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.RoundedRect(box, radius))
                {
                    if (day > today) ink = Theme.Dim; // still to come
                    else if (t.StandingShare is double share)
                    {
                        var fill = DayColor(share);
                        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                        ink = InkOn(fill);
                    }
                    else if (t.Any)
                    {
                        using (var b = new SolidBrush(Theme.Control)) g.FillPath(b, path); // only breaks and away
                        ink = Theme.Muted;
                    }
                    else
                    {
                        // Nothing recorded: a faint dashed outline.
                        using (var pen = new Pen(Theme.Border, Math.Max(1f, _ui.Scale)) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
                        ink = Theme.Dim;
                        if (first == null || day < first.Value) ink = Theme.Blend(Theme.Bg, Theme.Dim, 0.8f);
                    }
                    if (day == _selected)
                        using (var pen = new Pen(Theme.Text, Math.Max(2f, 2f * _ui.Scale)))
                        using (var outline = Theme.RoundedRect(RectangleF.Inflate(box, -_ui.Scale, -_ui.Scale), radius - _ui.Scale))
                            g.DrawPath(pen, outline);
                    else if (i == _hoverCell)
                        using (var pen = new Pen(Theme.Muted, Math.Max(1f, _ui.Scale))) g.DrawPath(pen, path);
                }
                g.SmoothingMode = SmoothingMode.None;
                var font = day == today ? _ui.Semibold : _ui.Small;
                TextRenderer.DrawText(g, day.Day.ToString(CultureInfo.InvariantCulture), font,
                    new Point(r.X + _ui.S(6), r.Y + _ui.S(4)), ink, Flags);
            }
            if (Focused && ShowFocusCues)
            {
                var r = Rectangle.Inflate(CellRect(Lead + _selected.Day - 1), _ui.S(3), _ui.S(3));
                using (var pen = new Pen(Theme.Muted) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, r);
            }
        }

        private void PaintPanel(Graphics g, DayTotals t)
        {
            var p = PanelRect;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.RoundedRect(new RectangleF(p.X + 0.5f, p.Y + 0.5f, p.Width - 1, p.Height - 1), _ui.S(Ui.Radius)))
            using (var b = new SolidBrush(Theme.Surface))
                g.FillPath(b, path);
            g.SmoothingMode = SmoothingMode.None;

            int pad = _ui.S(16), x = p.X + pad, w = p.Width - 2 * pad, y = p.Y + pad, line = _ui.S(24);
            string title = _selected == Today ? "Today, " + _selected.ToString("d MMMM", En) : _selected.ToString("dddd d MMMM", En);
            TextRenderer.DrawText(g, title, _ui.Semibold, new Rectangle(x, y, w, _ui.Semibold.Height), Theme.Text, Flags | TextFormatFlags.EndEllipsis);
            y += _ui.Semibold.Height + _ui.S(Ui.GapInline);

            var rows = new[]
            {
                (Activity.Stand, "立 Standing", t.Stand), (Activity.Sit, "座 Sitting", t.Sit),
                (Activity.Break, "休 Break", t.Break), (Activity.Away, "Away", t.Away),
            };
            foreach (var (_, label, time) in rows)
            {
                Row(g, label, Duration(time), x, y, w, line, time > TimeSpan.Zero);
                y += line;
            }
            var share = t.StandingShare;
            Row(g, "Standing share", share is double s ? $"{Math.Round(s * 100):0} %" : "–", x, y, w, line, share.HasValue);
            y += line + _ui.S(Ui.GapTight);

            // Standing against sitting, as one bar.
            var bar = new RectangleF(x, y, w, _ui.S(8));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.RoundedRect(bar, bar.Height / 2f))
            {
                using (var b = new SolidBrush(share.HasValue ? SitColor : Theme.Control)) g.FillPath(b, path);
                if (share is double sh && sh > 0)
                {
                    var state = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    using (var b = new SolidBrush(StandColor)) g.FillRectangle(b, bar.X, bar.Y, bar.Width * (float)sh, bar.Height);
                    g.Restore(state);
                }
            }
            g.SmoothingMode = SmoothingMode.None;
        }

        private void Row(Graphics g, string label, string value, int x, int y, int w, int h, bool strong)
        {
            var r = new Rectangle(x, y + TextMetrics.CenterOffset(_ui.Text), w, h);
            TextRenderer.DrawText(g, label, _ui.Text, r, Theme.Muted, Flags | TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            TextRenderer.DrawText(g, value, _ui.Text, r, strong ? Theme.Text : Theme.Dim, Flags | TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }

        /// <summary>"2 h 5 min", "45 min", "0 min".</summary>
        public static string Duration(TimeSpan t)
        {
            int min = (int)Math.Round(t.TotalMinutes);
            if (min < 60) return $"{min} min";
            return min % 60 == 0 ? $"{min / 60} h" : $"{min / 60} h {min % 60} min";
        }

        /// <summary>The picked day from its first to its last recorded hour, coloured by activity; gaps stay empty.</summary>
        private void PaintTimeline(Graphics g, DateTime today)
        {
            var bar = new RectangleF(0, BarTop, Width - 1, _ui.S(BarH));
            var segments = _stats.Store.Day(_selected);
            var zone = _stats.Store.Zone;
            DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, zone);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = Theme.RoundedRect(bar, _ui.S(Ui.Radius)))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, track);
                if (segments.Count == 0)
                {
                    g.SmoothingMode = SmoothingMode.None;
                    TextRenderer.DrawText(g, "Nothing recorded on this day", _ui.Small, Rectangle.Round(bar), Theme.Dim,
                        Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    return;
                }

                // Whole hours around what's recorded (today: up to now).
                var startLocal = Local(segments[0].FromUtc);
                var endLocal = Local(segments.Max(s => s.ToUtc));
                if (_selected == today && Local(DateTime.UtcNow) > endLocal) endLocal = Local(DateTime.UtcNow);
                var from = startLocal.Date.AddHours(startLocal.Hour);
                var to = endLocal.Date.AddHours(endLocal.Hour);
                if (to < endLocal) to = to.AddHours(1);
                if (to <= from) to = from.AddHours(1);
                double span = (to - from).TotalSeconds;
                float X(DateTime local) => bar.Left + (float)((local - from).TotalSeconds / span) * bar.Width;

                var state = g.Save();
                g.SetClip(track, CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.None;
                foreach (var s in segments)
                {
                    float a = X(Local(s.FromUtc)), z = X(Local(s.ToUtc));
                    if (z - a < 0.5f) continue;
                    Fill(g, s.What, new RectangleF(a, bar.Top, z - a, bar.Height));
                }
                g.Restore(state);

                // Now, on today's line.
                if (_selected == today)
                {
                    float nx = X(Local(DateTime.UtcNow));
                    using (var pen = new Pen(Theme.Text, Math.Max(2f, 2f * _ui.Scale)))
                        g.DrawLine(pen, nx, bar.Top - _ui.S(3), nx, bar.Bottom + _ui.S(3));
                }

                // Hour labels: as many as fit, on whole hours.
                g.SmoothingMode = SmoothingMode.None;
                int hours = (int)Math.Round((to - from).TotalHours);
                int labelW = TextRenderer.MeasureText(g, Hour(new DateTime(2000, 1, 1, 23, 0, 0)), _ui.Small, Size.Empty, Flags).Width;
                int step = new[] { 1, 2, 3, 4, 6, 12 }.FirstOrDefault(n => (hours / n + 1) * (labelW + _ui.S(16)) <= bar.Width);
                if (step == 0) step = 12;
                int ty = (int)bar.Bottom + _ui.S(TickGap);
                for (int h = 0; h <= hours; h++)
                {
                    var at = from.AddHours(h);
                    if (at.Hour % step != 0 && !(step == 1)) continue;
                    string text = Hour(at);
                    int w = TextRenderer.MeasureText(g, text, _ui.Small, Size.Empty, Flags).Width;
                    int x = (int)Math.Round(X(at) - w / 2f);
                    x = Math.Max(0, Math.Min(Width - w, x));
                    TextRenderer.DrawText(g, text, _ui.Small, new Point(x, ty), Theme.Dim, Flags);
                }
            }
            g.SmoothingMode = SmoothingMode.None;
        }

        /// <summary>An hour in the user's own clock format (e.g. 14:00 or 2 PM).</summary>
        private static string Hour(DateTime t)
        {
            string pattern = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern;
            return pattern.Contains("H") ? t.ToString("H:mm", CultureInfo.CurrentCulture) : t.ToString("h tt", CultureInfo.CurrentCulture);
        }
    }
}
