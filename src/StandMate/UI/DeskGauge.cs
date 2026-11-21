using System;
using System.Drawing;
using System.Windows.Forms;
using StandMate.Core;

namespace StandMate.UI
{
    /// <summary>
    /// A horizontal height scale: the sitting and standing ranges as bands, and a marker at the desk's current height.
    /// </summary>
    internal sealed class DeskGauge : Control
    {
        private readonly Ui _ui;
        private readonly Settings _settings;
        private double? _heightMm;
        private bool _steady;

        public DeskGauge(Ui ui, Settings settings, int width = 360)
        {
            _ui = ui;
            _settings = settings;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = ui.S(width, 58);
            Margin = ui.P(0, 2, 0, 8);
        }

        /// <summary>The height to mark, in mm; null hides the marker. <paramref name="steady"/> draws it solid.</summary>
        public void Show(double? heightMm, bool steady)
        {
            if (_heightMm == heightMm && _steady == steady) return;
            _heightMm = heightMm;
            _steady = steady;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            var s = _settings;

            // The scale: a bit beyond both ranges, in whole 10 cm.
            double lo = Math.Floor((s.SitMinMm - 100) / 100.0) * 100;
            double hi = Math.Ceiling((s.StandMaxMm + 100) / 100.0) * 100;
            int pad = _ui.S(4);
            int top = _ui.S(20), barH = _ui.S(16);
            var bar = new Rectangle(pad, top, Width - 2 * pad, barH);
            float X(double mm) => bar.Left + (float)((Math.Max(lo, Math.Min(hi, mm)) - lo) / (hi - lo) * bar.Width);

            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = Theme.RoundedRect(bar, barH / 2f))
            using (var b = new SolidBrush(Theme.Surface))
                g.FillPath(b, path);

            var small = _ui.Small;
            const TextFormatFlags centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            void Band(int fromMm, int toMm, int alpha, string label)
            {
                float x1 = X(fromMm), x2 = X(toMm);
                var r = new RectangleF(x1, bar.Top, Math.Max(2, x2 - x1), bar.Height);
                using (var b = new SolidBrush(Color.FromArgb(alpha, Theme.Accent))) g.FillRectangle(b, r);
                TextRenderer.DrawText(g, label, small, Rectangle.Round(r), Theme.Text, centre);
                // Range ends underneath.
                var below = new Rectangle((int)x1 - _ui.S(20), bar.Bottom + _ui.S(2), _ui.S(40), _ui.S(16));
                TextRenderer.DrawText(g, (fromMm / 10.0).ToString("0"), small, below, Theme.Muted, centre);
                below.X = (int)x2 - _ui.S(20);
                TextRenderer.DrawText(g, (toMm / 10.0).ToString("0"), small, below, Theme.Muted, centre);
            }
            Band(s.SitMinMm, s.SitMaxMm, 70, "座 sit");
            Band(s.StandMinMm, s.StandMaxMm, 130, "立 stand");

            if (_heightMm is double h)
            {
                float x = X(h);
                bool outside = h < lo || h > hi;
                var colour = _steady ? Theme.Text : Theme.Muted;
                using (var pen = new Pen(colour, Math.Max(2f, _ui.Scale * 2.5f)))
                    g.DrawLine(pen, x, bar.Top - _ui.S(3), x, bar.Bottom + _ui.S(3));
                string text = (outside ? (h < lo ? "◂ " : "") : "") + DeskFormat.Cm(h) + (outside && h > hi ? " ▸" : "");
                var size = TextRenderer.MeasureText(g, text, _ui.Semibold);
                int tx = (int)Math.Max(0, Math.Min(Width - size.Width, x - size.Width / 2f));
                TextRenderer.DrawText(g, text, _ui.Semibold, new Point(tx, 0), colour, TextFormatFlags.NoPrefix);
            }
        }
    }
}
