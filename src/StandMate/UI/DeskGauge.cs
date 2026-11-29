using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using StandMate.Core;

namespace StandMate.UI
{
    /// <summary>
    /// A height scale, the same style lying down (the calibration dialog) or standing up like a ruler (the Sensor page,
    /// higher is up): a pill-shaped track with a grey border, the sitting and standing ranges filling it from border to
    /// border with round ends (where a range reaches an end of the track it takes the track's round end), and a dashed
    /// line with a pointer and the reading at the desk's current height. It only shows: the ranges are set in the
    /// number boxes beside it. The scale is always the whole span the ranges may take, 30 to 170 cm.
    /// </summary>
    internal sealed class DeskGauge : Control
    {
        private readonly Ui _ui;
        private readonly Settings _settings;
        private readonly bool _vertical;
        private double? _heightMm;
        private bool _steady;

        /// <param name="width">Horizontal: its width (px at 96 DPI). Vertical: set its size afterwards.</param>
        public DeskGauge(Ui ui, Settings settings, int width = 360, bool vertical = false)
        {
            _ui = ui;
            _settings = settings;
            _vertical = vertical;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = vertical ? ui.S(VerticalWidth, 160) : ui.S(width, 72);
            Margin = vertical ? Padding.Empty : ui.P(0, 2, 0, 8);
        }

        /// <summary>The vertical gauge's width (px at 96 DPI): the track, and room for the reading beside it.</summary>
        public const int VerticalWidth = 112;

        /// <summary>The height to mark, in mm; null hides the marker. <paramref name="steady"/> draws it solid.</summary>
        public void Show(double? heightMm, bool steady)
        {
            if (_heightMm == heightMm && _steady == steady) return;
            _heightMm = heightMm;
            _steady = steady;
            Invalidate();
        }

        private const double Lo = SensorRange.RangeMinMm, Hi = SensorRange.RangeMaxMm;

        /// <summary>The track. Heights run along it bottom to top (vertical) or left to right (horizontal).</summary>
        private RectangleF Track => _vertical
            ? new RectangleF(_ui.S(8), _ui.S(2), _ui.S(30), Height - _ui.S(4) - 1)
            : new RectangleF(_ui.S(4), _ui.S(24), Width - _ui.S(8) - 1, _ui.S(28));

        /// <summary>Where a height falls along the track (y when vertical, x when horizontal).</summary>
        private float Along(double mm)
        {
            var t = Track;
            double k = (Math.Max(Lo, Math.Min(Hi, mm)) - Lo) / (Hi - Lo);
            return _vertical ? t.Bottom - (float)(k * t.Height) : t.Left + (float)(k * t.Width);
        }

        /// <summary>The part of the track between two heights, across its whole thickness.</summary>
        private RectangleF Span(double fromMm, double toMm)
        {
            var t = Track;
            float a = Along(fromMm), b = Along(toMm), lo = Math.Min(a, b), hi = Math.Max(a, b);
            return _vertical ? new RectangleF(t.Left, lo, t.Width, hi - lo) : new RectangleF(lo, t.Top, hi - lo, t.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            var s = _settings;
            var track = Track;
            float thick = _vertical ? track.Width : track.Height;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var trackPath = Theme.RoundedRect(track, thick / 2f))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, trackPath);

                // The ranges, clipped to the track so they meet its border and take its round ends.
                var state = g.Save();
                g.SetClip(trackPath, CombineMode.Intersect);
                foreach (var (lo, hi, alpha) in new[] { (s.SitMinMm, s.SitMaxMm, 77), (s.StandMinMm, s.StandMaxMm, 140) })
                {
                    var r = Span(lo, hi);
                    using (var band = Theme.RoundedRect(r, Math.Min(r.Width, r.Height) / 2f))
                    using (var b = new SolidBrush(Color.FromArgb(alpha, Theme.Accent)))
                        g.FillPath(b, band);
                }
                g.Restore(state);

                // Their labels.
                foreach (var (lo, hi, kanji, word) in new[] { (s.SitMinMm, s.SitMaxMm, "座", "座 sit"), (s.StandMinMm, s.StandMaxMm, "立", "立 stand") })
                {
                    var r = Span(lo, hi);
                    if (_vertical)
                    {
                        if (r.Height >= _ui.Small.Height + _ui.S(6)) Theme.DrawCentered(g, kanji, _ui.Small, r, Theme.Text);
                    }
                    else
                    {
                        var rect = Rectangle.Round(r);
                        rect.Y += TextMetrics.CenterOffset(_ui.Small);
                        TextRenderer.DrawText(g, word, _ui.Small, rect, Theme.Text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    }
                }

                // The border on top, so the ranges meet it exactly.
                using (var pen = new Pen(Theme.Muted, Math.Max(1f, 1.25f * _ui.Scale))) g.DrawPath(pen, trackPath);
            }

            // Horizontal: the ranges' ends as numbers underneath (kept inside the gauge).
            if (!_vertical)
            {
                const TextFormatFlags centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                               TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                foreach (int mm in new[] { s.SitMinMm, s.SitMaxMm, s.StandMinMm, s.StandMaxMm })
                {
                    int x = Math.Max(0, Math.Min(Width - _ui.S(40), (int)Along(mm) - _ui.S(20)));
                    TextRenderer.DrawText(g, (mm / 10.0).ToString("0"), _ui.Small,
                        new Rectangle(x, (int)track.Bottom + _ui.S(4), _ui.S(40), _ui.S(16)), Theme.Muted, centre);
                }
            }

            // The desk's height: only an indicator, so a dashed line across the track, a small pointer, the reading.
            if (_heightMm is double h)
            {
                float a = Along(h);
                var colour = _steady ? Theme.Text : Theme.Muted;
                var readingColour = _steady ? Theme.Accent : Theme.Blend(Theme.Bg, Theme.Accent, 0.6f);
                float ps = _ui.S(4);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.FromArgb(190, colour), Math.Max(1f, _ui.Scale * 1.25f)) { DashStyle = DashStyle.Dash })
                using (var b = new SolidBrush(colour))
                {
                    if (_vertical)
                    {
                        g.DrawLine(pen, track.Left, a, track.Right, a);
                        float px = track.Right + _ui.S(4);
                        g.FillPolygon(b, new[] { new PointF(px, a), new PointF(px + ps, a - ps), new PointF(px + ps, a + ps) });
                    }
                    else
                    {
                        g.DrawLine(pen, a, track.Top, a, track.Bottom);
                        float py = track.Top - _ui.S(3);
                        g.FillPolygon(b, new[] { new PointF(a, py), new PointF(a - ps, py - ps), new PointF(a + ps, py - ps) });
                    }
                }
                g.SmoothingMode = SmoothingMode.None;

                var font = _ui.Semibold;
                const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                if (_vertical)
                {
                    string text = (h > Hi ? "▴ " : h < Lo ? "▾ " : "") + DeskFormat.Cm(h);
                    int tx = (int)(track.Right + _ui.S(4) + ps) + _ui.S(5), th = font.Height;
                    int ty = (int)Math.Max(0, Math.Min(Height - th, a - th / 2f + TextMetrics.CenterOffset(font)));
                    TextRenderer.DrawText(g, text, font, new Rectangle(tx, ty, Width - tx, th), readingColour, flags);
                }
                else
                {
                    string text = (h < Lo ? "◂ " : "") + DeskFormat.Cm(h) + (h > Hi ? " ▸" : "");
                    var size = TextRenderer.MeasureText(g, text, font, Size.Empty, flags);
                    int tx = (int)Math.Max(0, Math.Min(Width - size.Width, a - size.Width / 2f));
                    TextRenderer.DrawText(g, text, font, new Point(tx, 0), readingColour, flags);
                }
            }
        }
    }
}
