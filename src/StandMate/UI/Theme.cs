using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using StandMate.Core;
using StandMate.Platform;

namespace StandMate.UI
{
    /// <summary>One colour scheme: a quiet dark base and a single muted accent.</summary>
    internal sealed class Palette
    {
        public string Id, Name, Kanji, Description;
        public Color Bg, Surface, Control, ControlHover, Border, Accent, AccentHover;

        public static readonly Palette[] All =
        {
            // The original look; the neutral greys are shared by the other themes, only slightly tinted.
            new Palette
            {
                Id = ThemeIds.Sakura, Name = "Sakura", Kanji = "桜", Description = "Cherry blossom pink",
                Bg = Theme.Hex(0x1C1D22), Surface = Theme.Hex(0x26272E), Control = Theme.Hex(0x2F3038),
                ControlHover = Theme.Hex(0x3A3B45), Border = Theme.Hex(0x42434D),
                Accent = Theme.Hex(0xE39AAE), AccentHover = Theme.Hex(0xEDB1C1),
            },
            new Palette
            {
                Id = ThemeIds.Minty, Name = "Minty", Kanji = "薄荷", Description = "Fresh mint green",
                Bg = Theme.Hex(0x1A1E1E), Surface = Theme.Hex(0x232828), Control = Theme.Hex(0x2C3232),
                ControlHover = Theme.Hex(0x363E3D), Border = Theme.Hex(0x3F4847),
                Accent = Theme.Hex(0x8FD6B8), AccentHover = Theme.Hex(0xA9E2CA),
            },
            new Palette
            {
                Id = ThemeIds.Lavender, Name = "Lavender", Kanji = "藤", Description = "Soft wisteria purple",
                Bg = Theme.Hex(0x1D1C23), Surface = Theme.Hex(0x27262F), Control = Theme.Hex(0x302F3A),
                ControlHover = Theme.Hex(0x3B3A47), Border = Theme.Hex(0x44434F),
                Accent = Theme.Hex(0xB5A3E6), AccentHover = Theme.Hex(0xC7B9EE),
            },
            new Palette
            {
                Id = ThemeIds.Sky, Name = "Sky", Kanji = "空", Description = "Clear sky blue",
                Bg = Theme.Hex(0x1B1D22), Surface = Theme.Hex(0x25282E), Control = Theme.Hex(0x2E3138),
                ControlHover = Theme.Hex(0x393D45), Border = Theme.Hex(0x42464E),
                Accent = Theme.Hex(0x8EC1E8), AccentHover = Theme.Hex(0xA9D0EE),
            },
            new Palette
            {
                Id = ThemeIds.Lemon, Name = "Lemon", Kanji = "檸檬", Description = "Fresh lemon yellow",
                Bg = Theme.Hex(0x1F1D1B), Surface = Theme.Hex(0x292724), Control = Theme.Hex(0x33302C),
                ControlHover = Theme.Hex(0x3E3A35), Border = Theme.Hex(0x48443E),
                Accent = Theme.Hex(0xE6D27A), AccentHover = Theme.Hex(0xEEDE98),
            },
        };

        public static Palette Get(string id) => Array.Find(All, p => p.Id == id) ?? All[0];
    }

    /// <summary>The colours in use: <see cref="Palette.Get"/> of the chosen theme (Sakura by default).</summary>
    internal static class Theme
    {
        public static Palette Current { get; private set; }

        /// <summary>Switches the theme. Windows built afterwards use it; the caller refreshes open ones.</summary>
        public static void Apply(string id) => Current = Palette.Get(id);

        public static Color Bg => (Current ?? Palette.All[0]).Bg;
        public static Color Surface => (Current ?? Palette.All[0]).Surface;
        public static Color Control => (Current ?? Palette.All[0]).Control;
        public static Color ControlHover => (Current ?? Palette.All[0]).ControlHover;
        public static Color Border => (Current ?? Palette.All[0]).Border;
        public static Color Accent => (Current ?? Palette.All[0]).Accent;
        public static Color AccentHover => (Current ?? Palette.All[0]).AccentHover;
        public static readonly Color Text = Hex(0xE7E7EA);
        public static readonly Color Muted = Hex(0x9A9BA3);
        public static readonly Color Error = Hex(0xEE8A7A);
        public static readonly Color Dim = Hex(0x6E6F78);

        /// <summary>Point-sized font for menus (WinForms scales ToolStrip menus itself).</summary>
        public static readonly Font MenuFont = new Font("Segoe UI", 9.75F); // 13 px at 96 DPI, like the settings' body text

        public const string KanjiFontName = "Yu Gothic UI";

        public static Color Hex(int rgb) => Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

        public static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

        /// <summary>Dark title bar + caption colour matching the window (Windows 10 2004+ / 11).</summary>
        public static void DarkTitleBar(IntPtr hwnd)
        {
            int on = 1;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
            int caption = ColorRef(Bg);
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
        }

        /// <summary>A faint line between parts of a page.</summary>
        public static Color Divider => Blend(Bg, Border, 0.6f);

        public static Color Blend(Color a, Color b, float t) => Color.FromArgb(
            (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));

        public static GraphicsPath RoundedRect(RectangleF r, float radius) => RoundedRect(r, radius, true, true);

        /// <summary>A rectangle with its top and/or bottom corners rounded.</summary>
        public static GraphicsPath RoundedRect(RectangleF r, float radius, bool top, bool bottom)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            if (d <= 0 || (!top && !bottom)) { p.AddRectangle(r); return p; }
            if (top)
            {
                p.AddArc(r.Left, r.Top, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            }
            else
            {
                p.AddLine(r.Left, r.Top, r.Right, r.Top);
            }
            if (bottom)
            {
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            }
            else
            {
                p.AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
            }
            p.CloseFigure();
            return p;
        }

        /// <summary>
        /// Draws short text (a screen number) centred on its actual ink, not on the font's line box, whose room for
        /// accents above makes text look low.
        /// </summary>
        public static void DrawCentered(Graphics g, string text, Font font, RectangleF r, Color color)
        {
            using (var path = new GraphicsPath())
            {
                path.AddString(text, font.FontFamily, (int)font.Style, TextMetrics.EmPixels(font), PointF.Empty, StringFormat.GenericTypographic);
                var b = path.GetBounds();
                using (var m = new Matrix())
                {
                    m.Translate(r.X + (r.Width - b.Width) / 2f - b.X, r.Y + (r.Height - b.Height) / 2f - b.Y);
                    path.Transform(m);
                }
                var old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
                g.SmoothingMode = old;
            }
        }
    }

    /// <summary>
    /// The tray menu and popup menus in the settings window's style: the surface colour, body-sized text, roomy items
    /// with a rounded highlight, the accent bar for the checked item (as in drop-down lists), chevron arrows, faint
    /// separators, and rounded corners with a themed border (Windows 11). Use <see cref="Style"/> on each menu.
    /// </summary>
    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new Colors()) { RoundedEdges = false; }

        /// <summary>Pixels at the menu's DPI (menus are point-sized and scaled by WinForms itself).</summary>
        private static float S(ToolStrip t, float px) => px * (t?.DeviceDpi ?? 96) / 96f;

        /// <summary>Sets up a menu (or a submenu's drop-down) for this renderer: padding, item sizes and corners.</summary>
        public static void Style(ToolStripDropDown menu, DarkMenuRenderer renderer = null)
        {
            menu.Renderer = renderer ?? menu.Renderer as DarkMenuRenderer ?? new DarkMenuRenderer();
            menu.Font = Theme.MenuFont;
            int v = (int)Math.Round(S(menu, 6)), h = (int)Math.Round(S(menu, 4));
            menu.Padding = new Padding(h, v, h, v);
            void StyleItem(ToolStripItem item)
            {
                if (item is ToolStripSeparator sep) { sep.Margin = new Padding(0, h, 0, h); return; }
                if (item is ToolStripControlHost) return; // sized by its control (padding would shrink e.g. a MenuIconBar)
                int pad = (int)Math.Round(S(menu, 5));
                item.Padding = new Padding(0, pad, 0, pad);
                if (item is ToolStripMenuItem mi && mi.HasDropDown) Style(mi.DropDown, menu.Renderer as DarkMenuRenderer);
            }
            foreach (ToolStripItem item in menu.Items) StyleItem(item);
            menu.ItemAdded += (s, e) => StyleItem(e.Item);
            // Windows 11: rounded corners and a border in the theme (ignored, harmlessly, on Windows 10).
            menu.Opened += (s, e) =>
            {
                int round = Native.DWMWCP_ROUND, border = Theme.ColorRef(Theme.Border);
                Native.DwmSetWindowAttribute(menu.Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
                Native.DwmSetWindowAttribute(menu.Handle, Native.DWMWA_BORDER_COLOR, ref border, sizeof(int));
            };
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Border))
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var g = e.Graphics;
            float left, right;
            Across(e.Item, e.ToolStrip, S(e.ToolStrip, 2), out left, out right);
            var r = new RectangleF(left, 0.5f, right - left, e.Item.Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.RoundedRect(r, S(e.ToolStrip, 4)))
            using (var b = new SolidBrush(e.Item.Pressed ? Theme.Control : Theme.ControlHover))
                g.FillPath(b, path);
            g.SmoothingMode = SmoothingMode.Default;
        }

        /// <summary>
        /// Where a highlight or line across an item starts and ends (item coordinates), the same distance from both
        /// edges of the menu. An item's own bounds reach further on the right than on the left, so they can't be used.
        /// </summary>
        private static void Across(ToolStripItem item, ToolStrip menu, float inset, out float left, out float right)
        {
            float edge = item.Bounds.Left + inset; // from the menu's left edge
            left = inset;
            right = Math.Min(item.Width, (menu?.Width ?? item.Width) - edge - item.Bounds.Left);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // Drawn here rather than by the base renderer: its text box isn't centred in the item (the padding makes it
            // sit high). Centred on the whole item instead, shifted by the font's optical centre like the window's text.
            var color = e.Item.Enabled ? Theme.Text : Theme.Muted;
            var font = e.TextFont ?? e.Item.Font;
            var r = new Rectangle(e.TextRectangle.X, TextMetrics.CenterOffset(font), e.Item.Width - e.TextRectangle.X, e.Item.Height);
            TextRenderer.DrawText(e.Graphics, e.Text, font, r, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            // A chevron like the drop-downs', pointing right.
            var g = e.Graphics;
            var r = e.ArrowRectangle;
            float s = S(e.Item?.Owner, 3.5f), cx = r.X + r.Width / 2f - S(e.Item?.Owner, 6), cy = r.Y + r.Height / 2f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(e.Item != null && e.Item.Selected ? Theme.Text : Theme.Muted, Math.Max(1.5f, S(e.Item?.Owner, 1.5f)))
                   { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(cx - s / 2, cy - s), new PointF(cx + s / 2, cy), new PointF(cx - s / 2, cy + s) });
            g.SmoothingMode = SmoothingMode.Default;
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // The accent bar the drop-down lists use for their chosen item.
            var g = e.Graphics;
            float bw = Math.Max(3f, S(e.ToolStrip, 3)), h = e.Item.Height * 0.42f;
            var r = new RectangleF(e.ImageRectangle.X + (e.ImageRectangle.Width - bw) / 2f, (e.Item.Height - h) / 2f, bw, h);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.RoundedRect(r, bw / 2f))
            using (var b = new SolidBrush(Theme.Accent))
                g.FillPath(b, path);
            g.SmoothingMode = SmoothingMode.Default;
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            Across(e.Item, e.ToolStrip, S(e.ToolStrip, 8), out float left, out float right);
            int y = e.Item.Height / 2;
            using (var pen = new Pen(Theme.Divider))
                e.Graphics.DrawLine(pen, left, y, right, y);
        }

        private sealed class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Theme.Surface;
            public override Color ImageMarginGradientBegin => Theme.Surface;
            public override Color ImageMarginGradientMiddle => Theme.Surface;
            public override Color ImageMarginGradientEnd => Theme.Surface;
            public override Color MenuBorder => Theme.Border;
            public override Color MenuItemBorder => Theme.ControlHover;
            public override Color MenuItemSelected => Theme.ControlHover;
            public override Color MenuItemSelectedGradientBegin => Theme.ControlHover;
            public override Color MenuItemSelectedGradientEnd => Theme.ControlHover;
            public override Color MenuItemPressedGradientBegin => Theme.Control;
            public override Color MenuItemPressedGradientEnd => Theme.Control;
            public override Color SeparatorDark => Theme.Divider;
            public override Color SeparatorLight => Theme.Surface;
            public override Color CheckBackground => Theme.Surface;
            public override Color CheckSelectedBackground => Theme.ControlHover;
            public override Color CheckPressedBackground => Theme.ControlHover;
        }
    }
}
