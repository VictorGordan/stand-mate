using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using StandMate.Core;

namespace StandMate.UI
{
    /// <summary>
    /// The faint watermark behind the settings window's sidebar, per theme: a few large shapes in the accent colour at
    /// 6–9% opacity, cropped by the sidebar's edges; the text sits on top of them. Drawn here as vector shapes, no
    /// images. Sakura: plain blossoms; Minty: leaves; Lavender: a lavender sprig; Sky: clouds; Lemon: a slice and a
    /// half slice.
    /// Positions are in px at 96 DPI on the 184 px wide sidebar; "from the bottom" ones follow its height.
    /// </summary>
    internal static class SidebarArt
    {
        public static bool Has(string themeId) => Array.IndexOf(ThemeIds.All, themeId) >= 0;

        /// <summary>The sidebar's background: its surface colour with the theme's watermark. Null when the theme has none.</summary>
        public static Bitmap Render(string themeId, Size size, float scale)
        {
            if (!Has(themeId) || size.Width <= 0 || size.Height <= 0) return null;
            float h = size.Height / scale; // the sidebar's height in 96-DPI units, for shapes placed from the bottom

            using (var layer = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(layer))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    var accent = Theme.Accent;
                    if (themeId == ThemeIds.Sakura)
                    {
                        Fill(g, Blossom(), 184 - 18, h - 120, 5.2f, 18, accent, 0.09f, scale);
                        Fill(g, Blossom(), 28, 300, 2.2f, 50, accent, 0.06f, scale);
                        Fill(g, Petal(), 140, 420, 1.2f, 140, accent, 0.07f, scale);
                    }
                    else if (themeId == ThemeIds.Minty)
                    {
                        Fill(g, Leaf(), 184 - 30, h - 110, 2.6f, 0, accent, 0.09f, scale);
                        Fill(g, Leaf(), 40, 330, 0.9f, 30, accent, 0.06f, scale, mirror: true);
                    }
                    else if (themeId == ThemeIds.Lavender)
                    {
                        // one tall sprig growing up from the bottom right, leaning left, its right leaf cut by the edge
                        Fill(g, FromPathData(LavenderSprig.PathData), 184 - 14, h + 8, 0.82f, -16, accent, 0.09f, scale);
                    }
                    else if (themeId == ThemeIds.Lemon)
                    {
                        // a large slice at the bottom right, cut by the edge, and a half slice under the menu
                        Fill(g, FromPathData(LemonSlices.Slice), 184 - 16, h - 104, 1.5f, 12, accent, 0.09f, scale);
                        Fill(g, FromPathData(LemonSlices.Wedge), 40, 420, 0.6f, -24, accent, 0.06f, scale);
                    }
                    else // Sky
                    {
                        Fill(g, Cloud(), 184 - 30, h - 110, 3.2f, 0, accent, 0.09f, scale);
                        Fill(g, Cloud(), 40, 330, 1.3f, 0, accent, 0.06f, scale);
                    }
                }

                var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(result))
                {
                    g.Clear(Theme.Surface);
                    g.DrawImageUnscaled(layer, 0, 0);
                }
                return result;
            }
        }

        /// <summary>Fills a shape (drawn around 0,0) at x, y (px at 96 DPI), turned and sized, in one colour; mirrored left to right first if asked.</summary>
        private static void Fill(Graphics g, GraphicsPath shape, float x, float y, float size, float degrees, Color color, float opacity, float scale, bool mirror = false)
        {
            using (shape)
            using (var m = new Matrix())
            using (var b = new SolidBrush(Color.FromArgb((int)Math.Round(255 * opacity), color)))
            {
                m.Translate(x * scale, y * scale);
                m.Rotate(degrees);
                m.Scale(mirror ? -size * scale : size * scale, size * scale);
                shape.Transform(m);
                g.FillPath(b, shape); // one path, so where its parts overlap they aren't darker
            }
        }

        /// <summary>One notched sakura petal, tip up, its base at 0,0 (about 18 units long).</summary>
        private static void AddPetal(GraphicsPath p, float degrees)
        {
            var pts = new[]
            {
                new PointF(0, 0), new PointF(-6, -4), new PointF(-7.5f, -13), new PointF(-3.2f, -18),
                new PointF(0, -15.6f), new PointF(3.2f, -18),
                new PointF(7.5f, -13), new PointF(6, -4), new PointF(0, 0),
            };
            using (var m = new Matrix())
            {
                m.Rotate(degrees);
                m.TransformPoints(pts);
            }
            p.StartFigure();
            p.AddBezier(pts[0], pts[1], pts[2], pts[3]);
            p.AddLine(pts[3], pts[4]);
            p.AddLine(pts[4], pts[5]);
            p.AddBezier(pts[5], pts[6], pts[7], pts[8]);
            p.CloseFigure();
        }

        private static GraphicsPath Petal()
        {
            var p = new GraphicsPath(FillMode.Winding);
            AddPetal(p, 0);
            return p;
        }

        /// <summary>A plain five-petal blossom with a round centre.</summary>
        private static GraphicsPath Blossom()
        {
            var p = new GraphicsPath(FillMode.Winding);
            for (int k = 0; k < 5; k++) AddPetal(p, 72 * k);
            p.AddEllipse(-2.4f, -2.4f, 4.8f, 4.8f);
            return p;
        }

        /// <summary>
        /// A mint leaf with a serrated edge, its veins cut out, about 80 by 72 units, centred near 0,0; its base points
        /// down-right. The veins are a second figure inside the outline, so <see cref="FillMode.Alternate"/> leaves them
        /// empty.
        /// </summary>
        private static GraphicsPath Leaf()
        {
            var p = new GraphicsPath(FillMode.Alternate);
            p.StartFigure();
            p.AddBezier(32, 32, 37, 25.5f, 40.2f, 16, 40, 8);
            p.AddBezier(40, 8, 39.8f, -4, 34, -13, 27.5f, -20);
            p.AddLine(27.5f, -20, 28, -15.8f);
            p.AddBezier(28, -15.8f, 24, -23, 17, -27.5f, 9.5f, -30.3f);
            p.AddLine(9.5f, -30.3f, 11.7f, -24.3f);
            p.AddBezier(11.7f, -24.3f, 4, -33, -9, -36, -19.7f, -35.5f);
            p.AddLine(-19.7f, -35.5f, -17.8f, -32.8f);
            p.AddBezier(-17.8f, -32.8f, -24, -35, -33, -34.5f, -40, -33.5f);
            p.AddBezier(-40, -33.5f, -38.5f, -23, -36, -14, -31, -9.8f);
            p.AddLine(-31, -9.8f, -33.5f, -10.5f);
            p.AddBezier(-33.5f, -10.5f, -31.5f, -2, -27, 6, -21, 9);
            p.AddLine(-21, 9, -24.5f, 9);
            p.AddBezier(-24.5f, 9, -19, 18, -12, 25, -6.2f, 26.5f);
            p.AddLine(-6.2f, 26.5f, -10.5f, 27.8f);
            p.AddBezier(-10.5f, 27.8f, -2, 33.5f, 7, 35.5f, 15.5f, 35.8f);
            p.AddBezier(15.5f, 35.8f, 23, 36, 28, 34.8f, 32, 32);
            p.CloseFigure();
            // veins
            p.StartFigure();
            p.AddBezier(32, 32, 30, 27, 28, 22, 26.9f, 19.74f);
            p.AddBezier(26.9f, 19.74f, 26.43f, 18.78f, 26.35f, 17.79f, 26.64f, 16.76f);
            p.AddBezier(26.64f, 16.76f, 28, 12, 27.5f, 3, 23.3f, -5.5f);
            p.AddBezier(23.3f, -5.5f, 25.5f, 2, 26.2f, 10, 24.79f, 13.51f);
            p.AddBezier(24.79f, 13.51f, 24.4f, 14.5f, 23.93f, 14.54f, 23.38f, 13.63f);
            p.AddBezier(23.38f, 13.63f, 21.5f, 10.5f, 18, 6.5f, 15.88f, 3.76f);
            p.AddBezier(15.88f, 3.76f, 15.23f, 2.92f, 14.89f, 1.97f, 14.88f, 0.9f);
            p.AddBezier(14.88f, 0.9f, 14.8f, -6, 12.5f, -12, 8.5f, -16.8f);
            p.AddBezier(8.5f, -16.8f, 11.2f, -12, 12.8f, -6, 12.73f, -1.6f);
            p.AddBezier(12.73f, -1.6f, 12.71f, -0.53f, 12.34f, -0.4f, 11.63f, -1.19f);
            p.AddBezier(11.63f, -1.19f, 10, -3, 6.5f, -6, 4.18f, -8.12f);
            p.AddBezier(4.18f, -8.12f, 3.39f, -8.84f, 2.75f, -9.67f, 2.26f, -10.62f);
            p.AddBezier(2.26f, -10.62f, 0.5f, -14, -3, -19, -7, -22.3f);
            p.AddBezier(-7, -22.3f, -4, -19, -1.5f, -15, -0.84f, -13.47f);
            p.AddBezier(-0.84f, -13.47f, -0.41f, -12.49f, -0.64f, -12.3f, -1.52f, -12.91f);
            p.AddBezier(-1.52f, -12.91f, -6, -16, -13, -20, -19.3f, -22.7f);
            p.AddBezier(-19.3f, -22.7f, -13, -19.5f, -8, -16, -5.07f, -13.77f);
            p.AddBezier(-5.07f, -13.77f, -4.22f, -13.12f, -4.32f, -12.92f, -5.36f, -13.16f);
            p.AddBezier(-5.36f, -13.16f, -9, -14, -14, -13.5f, -18.7f, -12);
            p.AddBezier(-18.7f, -12, -13, -13.5f, -5, -12.5f, -1.58f, -10.51f);
            p.AddBezier(-1.58f, -10.51f, -0.66f, -9.97f, 0.17f, -9.31f, 0.9f, -8.54f);
            p.AddBezier(0.9f, -8.54f, 3.5f, -5.8f, 7, -2, 9.45f, 0.8f);
            p.AddBezier(9.45f, 0.8f, 10.15f, 1.6f, 10.02f, 1.78f, 9.05f, 1.33f);
            p.AddBezier(9.05f, 1.33f, 4, -1, -3, -1.5f, -9.2f, -1);
            p.AddBezier(-9.2f, -1, -2, -1.5f, 7, 1.5f, 13.53f, 6.52f);
            p.AddBezier(13.53f, 6.52f, 14.38f, 7.17f, 15.08f, 7.95f, 15.65f, 8.85f);
            p.AddBezier(15.65f, 8.85f, 17, 11, 19, 14.5f, 20.21f, 16.61f);
            p.AddBezier(20.21f, 16.61f, 20.74f, 17.54f, 20.52f, 17.76f, 19.57f, 17.28f);
            p.AddBezier(19.57f, 17.28f, 12, 13.5f, 2, 11.5f, -9, 12.8f);
            p.AddBezier(-9, 12.8f, 2, 12.2f, 15, 17, 22.74f, 23.02f);
            p.AddBezier(22.74f, 23.02f, 23.58f, 23.67f, 24.38f, 24.38f, 25.13f, 25.13f);
            p.AddBezier(25.13f, 25.13f, 26.5f, 26.5f, 29, 29.5f, 32, 32);
            p.CloseFigure();
            return p;
        }

        /// <summary>
        /// A shape from SVG-style path data with only M, C and Z commands (<see cref="LavenderSprig"/>,
        /// <see cref="LemonSlices"/>). Outlines inside others, like the lines in the lavender's flower head or a rind's
        /// inner edge, are holes: <see cref="FillMode.Alternate"/> leaves them empty.
        /// </summary>
        private static GraphicsPath FromPathData(string data)
        {
            var p = new GraphicsPath(FillMode.Alternate);
            string[] t = data.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int i = 0;
            float Num() => float.Parse(t[i++], System.Globalization.CultureInfo.InvariantCulture);
            var at = PointF.Empty;
            while (i < t.Length)
            {
                string c = t[i++];
                if (c == "M") { p.StartFigure(); at = new PointF(Num(), Num()); }
                else if (c == "C")
                {
                    var c1 = new PointF(Num(), Num());
                    var c2 = new PointF(Num(), Num());
                    var end = new PointF(Num(), Num());
                    p.AddBezier(at, c1, c2, end);
                    at = end;
                }
                else if (c == "Z") p.CloseFigure();
                else throw new FormatException("Unexpected path command " + c);
            }
            return p;
        }

        /// <summary>A soft cloud, about 72 units wide, centred near 0,0.</summary>
        private static GraphicsPath Cloud()
        {
            var p = new GraphicsPath(FillMode.Winding);
            p.AddBezier(-28, 10, -38, 10, -38, -4, -26, -5);
            p.AddBezier(-26, -5, -25, -18, -8, -21, -3, -11);
            p.AddBezier(-3, -11, 2, -22, 22, -20, 22, -6);
            p.AddBezier(22, -6, 34, -6, 34, 10, 24, 10);
            p.CloseFigure();
            return p;
        }
    }
}
