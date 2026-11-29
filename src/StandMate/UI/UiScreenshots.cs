using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using StandMate.Core;

namespace StandMate.UI
{
    /// <summary>
    /// Developer helper: <c>StandMate.exe --ui-screenshots &lt;folder&gt;</c> renders every settings page (in the
    /// default theme; Schedule and Theme in the others), the open drop-downs, the ⓘ bubbles and the mate editor to PNG
    /// files. The windows are placed off-screen and the settings are read but never saved, so a running StandMate and
    /// the desktop are left alone. Sensor, breaks and away are turned on in memory so their rows show; the sensor is
    /// pointed at a port that isn't there, so no serial port is opened.
    /// </summary>
    internal static class UiScreenshots
    {
        private const uint PW_CLIENTONLY = 1, PW_RENDERFULLCONTENT = 2;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        public static int Run(string folder)
        {
            Directory.CreateDirectory(folder);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var settings = Settings.Load();
            settings.Sensor = true;
            settings.SensorPort = "COM255";
            settings.Breaks = true;        // so the pages show the rows these turn on
            settings.PauseWhenAway = true;
            settings.RecordStats = true;
            var host = new Host(settings);
            foreach (var palette in Palette.All)
            {
                settings.ThemeId = palette.Id;
                Theme.Apply(palette.Id);
                using (var form = new SettingsForm(host))
                {
                    form.ShowInTaskbar = false;
                    form.Location = new Point(-30000, -30000);
                    form.Show();
                    foreach (var page in SettingsForm.PageNames)
                    {
                        // Only the default theme gets every page; the others show where the colour matters.
                        if (palette != Palette.All[0] && page != "Schedule" && page != "Theme") continue;
                        form.ShowPage(page);
                        Application.DoEvents();
                        string name = $"{palette.Id}-{page.ToLowerInvariant()}";
                        using (var bmp = Capture(form)) bmp.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);

                        // The page's last ⓘ, as if hovered.
                        var info = FindAll<InfoIcon>(form).LastOrDefault(i => i.Visible);
                        if (info != null)
                        {
                            info.ShowBubble();
                            Application.DoEvents();
                            using (var bmp = Capture(form)) bmp.Save(Path.Combine(folder, name + "-info.png"), ImageFormat.Png);
                            InfoBubble.HideAll(form);
                        }
                        // The page's drop-downs, open (each drawn off-screen; no popup is shown).
                        int n = 0;
                        foreach (var drop in FindAll<DropDown>(form).Where(d => d.Visible && d.Items.Count > 0))
                            using (var open = drop.RenderOpen())
                                open.Save(Path.Combine(folder, $"{name}-dropdown{++n}.png"), ImageFormat.Png);
                    }
                    form.Close();
                }
            }

            // Stats before recording is turned on (made-up days are shown otherwise; the real ones aren't read).
            settings.ThemeId = Palette.All[0].Id;
            Theme.Apply(settings.ThemeId);
            settings.RecordStats = false;
            using (var form = new SettingsForm(host, "Stats") { ShowInTaskbar = false })
            {
                form.Location = new Point(-30000, -30000);
                form.Show();
                Application.DoEvents();
                using (var bmp = Capture(form)) bmp.Save(Path.Combine(folder, "sakura-stats-off.png"), ImageFormat.Png);
                form.Close();
            }
            settings.RecordStats = true;
            // A workday picked (with a lunch away and a break), in the default theme and the lightest one.
            foreach (var palette in new[] { Palette.All[0], Palette.All[Palette.All.Length - 1] })
            {
                Theme.Apply(palette.Id);
                using (var form = new SettingsForm(host, "Stats") { ShowInTaskbar = false })
                {
                    form.Location = new Point(-30000, -30000);
                    form.Show();
                    var day = DateTime.Today.AddDays(-1);
                    while (day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday) day = day.AddDays(-1);
                    FindAll<StatsView>(form).First().ShowDay(day);
                    Application.DoEvents();
                    using (var bmp = Capture(form)) bmp.Save(Path.Combine(folder, $"{palette.Id}-stats-day.png"), ImageFormat.Png);
                    form.Close();
                }
            }
            Theme.Apply(Palette.All[Palette.All.Length - 1].Id);

            // The mate editor (in the last theme), as "Edit…" opens it for the mate in use. Nothing is saved.
            if (host.ActiveMate != null)
                using (var editor = new MateEditorForm(MateStore.Load(host.ActiveMate.Folder) ?? host.ActiveMate, false, host, 1f))
                {
                    editor.ShowInTaskbar = false;
                    editor.StartPosition = FormStartPosition.Manual;
                    editor.Location = new Point(-30000, -30000);
                    editor.Show();
                    Application.DoEvents();
                    using (var bmp = Capture(editor)) bmp.Save(Path.Combine(folder, "mate-editor.png"), ImageFormat.Png);
                    editor.Close();
                }
            // The theme switch's window swap (off-screen): the new window takes the old one's place and the old one closes.
            {
                var before = new SettingsForm(host, "Theme") { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) };
                before.Show();
                Application.DoEvents();
                var after = new SettingsForm(host, before.CurrentPage) { ShowInTaskbar = false };
                after.ShowInPlaceOf(before);
                Application.DoEvents();
                File.WriteAllText(Path.Combine(folder, "swap.txt"),
                    $"old closed: {before.IsDisposed}, new visible: {after.Visible}, same place: {after.Location == new Point(-30000, -30000)}, page: {after.CurrentPage}\r\n");
                after.Close();
            }

            // The calibration dialog: its horizontal gauge matches the Sensor page's vertical one.
            using (var calibrate = new SensorCalibrationForm(host, 1f))
            {
                calibrate.ShowInTaskbar = false;
                calibrate.StartPosition = FormStartPosition.Manual;
                calibrate.Location = new Point(-30000, -30000);
                calibrate.Show();
                Application.DoEvents();
                using (var bmp = Capture(calibrate)) bmp.Save(Path.Combine(folder, "calibration.png"), ImageFormat.Png);
                calibrate.Close();
            }

            // A reminder popup for the mate in use, and a menu like the tray's: drawn without being shown.
            using (var popup = new ReminderPopup(PopupKind.Reminder, host.ActiveMate?.Cue(Phase.Stand), settings))
            using (var bmp = new Bitmap(popup.Width, popup.Height))
            {
                popup.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
                bmp.Save(Path.Combine(folder, "popup.png"), ImageFormat.Png);
            }
            using (var menu = new ContextMenuStrip())
            {
                DarkMenuRenderer.Style(menu);
                menu.Items.Add(new ToolStripMenuItem(host.StatusText()) { Enabled = false });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Stand now");
                var mode = new ToolStripMenuItem("Mode");
                mode.DropDownItems.Add(new ToolStripMenuItem("Fixed") { Checked = true });
                menu.Items.Add(mode);
                menu.Items.Add(new ToolStripMenuItem("Mate") { Checked = true });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Quit");
                menu.Items.Add(new ToolStripSeparator());
                var icons = MenuIconBar.AddTo(menu, (MenuIcon.Pause, "Pause", () => { }), (MenuIcon.Settings, "Settings", () => { }));
                menu.Size = menu.GetPreferredSize(Size.Empty);
                ((ToolStripMenuItem)menu.Items[2]).Select(); // as if hovered
                using (var bmp = new Bitmap(menu.Width, menu.Height))
                {
                    menu.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
                    // A hosted control isn't drawn with a menu that isn't on screen: add the icon row by hand.
                    var iconItem = menu.Items[menu.Items.Count - 1];
                    icons.Location = iconItem.Bounds.Location;
                    using (var row = new Bitmap(icons.Width, icons.Height))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        icons.DrawToBitmap(row, new Rectangle(Point.Empty, row.Size));
                        g.DrawImage(row, iconItem.Bounds.Location);
                    }
                    bmp.Save(Path.Combine(folder, "menu.png"), ImageFormat.Png);
                }
            }
            host.Sensor.Dispose();
            return 0;
        }

        /// <summary>What's really on screen (DrawToBitmap misses some controls' own painting).</summary>
        private static Bitmap Capture(Form form)
        {
            form.Refresh();
            var bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                try { PrintWindow(form.Handle, hdc, PW_CLIENTONLY | PW_RENDERFULLCONTENT); }
                finally { g.ReleaseHdc(hdc); }
            }
            return bmp;
        }

        private static IEnumerable<T> FindAll<T>(Control root) where T : Control
        {
            foreach (Control c in root.Controls)
            {
                if (c is T t) yield return t;
                foreach (var inner in FindAll<T>(c)) yield return inner;
            }
        }

        /// <summary>Stands in for the tray app: real settings and mates, nothing saved, played or installed.</summary>
        private sealed class Host : IAppHost
        {
            private readonly List<Mate> _mates = MateStore.LoadAll();

            public Host(Settings settings)
            {
                Settings = settings;
                Sensor = new SensorController(a => a(), settings);
            }

            public Settings Settings { get; }
            public IReadOnlyList<Mate> Mates => _mates;
            public Mate ActiveMate => _mates.FirstOrDefault(m => m.Id == Settings.MateId) ?? _mates.FirstOrDefault();
            public void SettingsChanged(bool scheduleChanged) { }
            public void SetActiveMate(string id) { }
            public void ReloadMates() { }
            public void Preview(Cue cue, bool repeat = true) { }
            public void StartPlacement(Action done) { }
            public void TestSound(string path) { }
            public string StatusText() => "Sitting · stand up in 23 min";
            public UpdateController Updater { get; } = new UpdateController(a => a(), (path, backup) => { });
            public SensorController Sensor { get; }
            public StatsRecorder Stats { get; } = new StatsRecorder(SampleStats());
        }

        /// <summary>Made-up days for the Stats page: about six weeks of workdays, kept in memory only.</summary>
        private static StatsStore SampleStats()
        {
            var store = new StatsStore(null);
            var rnd = new Random(7);
            var now = DateTime.Now;
            for (var day = now.Date.AddDays(-45); day <= now.Date; day = day.AddDays(1))
            {
                bool weekend = day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday;
                if (day < now.Date.AddDays(-40) || (weekend && rnd.Next(3) > 0)) continue;
                var t = day.AddHours(weekend ? 11 : 8.5 + rnd.Next(4) * 0.25);
                var end = day.AddHours(weekend ? 13 + rnd.Next(3) : 17 + rnd.Next(5) * 0.25);
                if (day == now.Date && end > now) end = now;
                bool stand = false;
                int sinceBreak = 0;
                while (t < end)
                {
                    Activity what; int minutes;
                    if (!weekend && t.Hour == 12 && t.Minute < 30 && sinceBreak > 0) { what = Activity.Away; minutes = 35 + rnd.Next(20); sinceBreak = 0; }
                    else if (sinceBreak >= 100) { what = Activity.Break; minutes = 5; sinceBreak = 0; }
                    else
                    {
                        what = stand ? Activity.Stand : Activity.Sit;
                        minutes = stand ? 10 + rnd.Next(14) : 30 + rnd.Next(25);
                        stand = !stand;
                        sinceBreak += minutes;
                    }
                    var to = t.AddMinutes(minutes);
                    if (to > end) to = end;
                    store.Add(new StatsSegment { FromUtc = t.ToUniversalTime(), ToUtc = to.ToUniversalTime(), What = what });
                    t = to;
                }
            }
            return store;
        }
    }
}
