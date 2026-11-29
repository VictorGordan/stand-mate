using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StandMate.UI
{
    /// <summary>The icons a <see cref="MenuIconBar"/> can show, drawn in code.</summary>
    internal enum MenuIcon { Pause, Resume, Settings }

    /// <summary>
    /// A row of icon buttons at the bottom of a menu (e.g. Pause and Settings in the tray menu), centred, each with a
    /// tooltip and a rounded highlight like the menu's items. A click closes the menu, then runs the button's action.
    /// </summary>
    internal sealed class MenuIconBar : Control
    {
        private readonly ToolStripDropDown _menu;
        private readonly List<(MenuIcon Icon, string Text, Action Action)> _buttons = new List<(MenuIcon, string, Action)>();
        private readonly ToolTip _tip;
        private readonly float _scale;
        private int _hot = -1, _down = -1;

        private MenuIconBar(ToolStripDropDown menu)
        {
            _menu = menu;
            _scale = menu.DeviceDpi / 96f;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Cursor = Cursors.Hand;
            _tip = new DarkToolTip(Theme.MenuFont, 1f) { InitialDelay = 400 };
            AccessibleRole = AccessibleRole.ToolBar;
        }

        private int S(float px) => (int)Math.Round(px * _scale);
        private Size ButtonSize => new Size(S(40), S(34));
        private int Gap => S(8);

        /// <summary>Adds a row of icon buttons to the end of <paramref name="menu"/>, as wide as the menu.</summary>
        public static MenuIconBar AddTo(ToolStripDropDown menu, params (MenuIcon Icon, string Text, Action Action)[] buttons)
        {
            var bar = new MenuIconBar(menu);
            bar._buttons.AddRange(buttons);
            bar.AccessibleName = string.Join(", ", Array.ConvertAll(buttons, b => b.Text));
            var host = new ToolStripControlHost(bar) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty };
            int width = buttons.Length * bar.ButtonSize.Width + (buttons.Length - 1) * bar.Gap;
            host.Size = bar.Size = new Size(width, bar.ButtonSize.Height + bar.S(4));
            menu.Items.Add(host);
            bar.FitWidth(host); // add it last, after the menu's other items
            return bar;
        }

        /// <summary>At least as wide as the menu's other items, so it doesn't widen the menu but can span it.</summary>
        private void FitWidth(ToolStripControlHost host)
        {
            int widest = 0;
            foreach (ToolStripItem item in _menu.Items)
                if (item != host && item.Available) widest = Math.Max(widest, item.GetPreferredSize(Size.Empty).Width);
            int w = Math.Max(host.Width, widest);
            host.Size = Size = new Size(w, Height);
        }

        private Rectangle ButtonRect(int i)
        {
            var size = ButtonSize;
            int total = _buttons.Count * size.Width + (_buttons.Count - 1) * Gap;
            // Centred on the menu, not on this bar (an item's bounds don't sit evenly in it).
            int centre = _menu.Width > 0 && Left >= 0 ? _menu.Width / 2 - Left : Width / 2;
            int x = Math.Max(0, Math.Min(Width - total, centre - total / 2)) + i * (size.Width + Gap);
            return new Rectangle(x, (Height - size.Height) / 2, size.Width, size.Height);
        }

        private int IndexAt(Point p)
        {
            for (int i = 0; i < _buttons.Count; i++) if (ButtonRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Location);
            if (i == _hot) return;
            _hot = i;
            _tip.SetToolTip(this, i >= 0 ? _buttons[i].Text : null);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { _down = IndexAt(e.Location); Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int i = IndexAt(e.Location);
            bool click = e.Button == MouseButtons.Left && i >= 0 && i == _down;
            _down = -1;
            Invalidate();
            if (!click) return;
            var action = _buttons[i].Action;
            _menu.Close(ToolStripDropDownCloseReason.ItemClicked);
            action();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < _buttons.Count; i++)
            {
                var r = ButtonRect(i);
                if (i == _hot)
                    using (var path = Theme.RoundedRect(new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), S(4)))
                    using (var b = new SolidBrush(i == _down ? Theme.Control : Theme.ControlHover))
                        g.FillPath(b, path);
                DrawIcon(g, _buttons[i].Icon, r, i == _hot ? Theme.Text : Theme.Muted);
            }
        }

        /// <summary>
        /// Draws an icon (set A, "Solid") centred in <paramref name="r"/>: the same shapes as its SVG, in a 24-unit box
        /// shown 20 px across. Pause: two rounded bars. Resume: a play triangle with soft corners. Settings: an
        /// eight-tooth gear with a round hole.
        /// </summary>
        private void DrawIcon(Graphics g, MenuIcon icon, Rectangle r, Color ink)
        {
            float k = S(20) / 24f, ox = r.X + (r.Width - 24 * k) / 2f, oy = r.Y + (r.Height - 24 * k) / 2f;
            PointF P(double x, double y) => new PointF(ox + (float)x * k, oy + (float)y * k);
            using (var b = new SolidBrush(ink))
                switch (icon)
                {
                    case MenuIcon.Pause:
                        // <rect x="6.2" y="4.5" width="4" height="15" rx="1.6"/> and the same at x="13.8"
                        foreach (float x in new[] { 6.2f, 13.8f })
                            using (var bar = Theme.RoundedRect(new RectangleF(ox + x * k, oy + 4.5f * k, 4 * k, 15 * k), 1.6f * k))
                                g.FillPath(b, bar);
                        break;
                    case MenuIcon.Resume:
                        // <path d="M8 5 L19 12 L8 19 Z" fill stroke-width="2.4" stroke-linejoin="round"/>
                        using (var path = new GraphicsPath())
                        using (var pen = new Pen(ink, 2.4f * k) { LineJoin = LineJoin.Round })
                        {
                            path.AddPolygon(new[] { P(8, 5), P(19, 12), P(8, 19) });
                            g.FillPath(b, path);
                            g.DrawPath(pen, path);
                        }
                        break;
                    case MenuIcon.Settings:
                        // Eight teeth: flat tops at radius 10 (±9°), roots at 7.6 (±16°) joined by arcs; a hole of 3.2.
                        using (var gear = new GraphicsPath { FillMode = FillMode.Alternate })
                        {
                            var pts = new List<PointF>();
                            const double ro = 10, ri = 7.6, ta = 9 * Math.PI / 180, tb = 16 * Math.PI / 180;
                            for (int t = 0; t < 8; t++)
                            {
                                double a = t * Math.PI / 4 - Math.PI / 2, next = a + Math.PI / 4;
                                pts.Add(P(12 + ri * Math.Cos(a - tb), 12 + ri * Math.Sin(a - tb)));
                                pts.Add(P(12 + ro * Math.Cos(a - ta), 12 + ro * Math.Sin(a - ta)));
                                pts.Add(P(12 + ro * Math.Cos(a + ta), 12 + ro * Math.Sin(a + ta)));
                                for (int i = 0; i <= 4; i++) // the root arc to the next tooth
                                {
                                    double c = (a + tb) + ((next - tb) - (a + tb)) * i / 4;
                                    pts.Add(P(12 + ri * Math.Cos(c), 12 + ri * Math.Sin(c)));
                                }
                            }
                            gear.AddPolygon(pts.ToArray());
                            float hole = 3.2f * k;
                            gear.AddEllipse(ox + 12 * k - hole, oy + 12 * k - hole, 2 * hole, 2 * hole);
                            g.FillPath(b, gear);
                        }
                        break;
                }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
