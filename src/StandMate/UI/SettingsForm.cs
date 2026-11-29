using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using StandMate.Core;
using StandMate.Platform;

namespace StandMate.UI
{
    /// <summary>
    /// The one settings window. Built entirely in code, scaled explicitly for its monitor's DPI
    /// (rebuilt when dragged to a monitor with a different DPI), and disposed when closed so the
    /// tray app stays light.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private const int FieldWidth = 100;
        private const int ContentWidth = 540;
        private const int SidebarWidth = 184;
        private const int Width96 = 800, Height96 = 740;
        /// <summary>Space between the sidebar and a page, and above it (px at 96 DPI).</summary>
        private const int PageLeft = 29, PageTop = 26;
        private static readonly string[] Pages = { "Schedule", "Breaks", "Mates", "Popup", "Sensor", "Stats", "Theme", "General" };
        public static IReadOnlyList<string> PageNames => Pages;

        private readonly IAppHost _host;
        private readonly Timer _statusTimer;
        private readonly List<RoundButton> _nav = new List<RoundButton>();
        private Ui _ui;
        private DarkToolTip _tip;
        private bool _taskbarIdentity;
        private Panel _sidebar, _content;
        private Bitmap _sidebarArt; // the sidebar's watermark, if the theme has one
        private Label _status;
        private TextBlock _updateLabel;
        private DropDown _versionCombo;
        private bool _fillingVersions;
        private bool _shownListing;
        private List<Version> _shownVersions;
        private UpdateStage _shownStage;
        private string _page = Pages[0];

        public SettingsForm(IAppHost host, string page = null)
        {
            _host = host;
            if (page != null && Array.IndexOf(Pages, page) >= 0) _page = page;
            _host.Updater.Changed += OnUpdateChanged;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Text = "StandMate";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Icon = AppIcon.Current;

            // Open centred on the monitor under the mouse, sized for that monitor's DPI.
            var screen = Screen.FromPoint(Cursor.Position);
            _ui = Ui.ForScreen(screen);
            Font = _ui.Text;
            ClientSize = _ui.S(Width96, Height96);
            var wa = screen.WorkingArea;
            if (Height > wa.Height) // a short screen: the page scrolls instead
                ClientSize = new Size(ClientSize.Width, Math.Max(_ui.S(400), ClientSize.Height - (Height - wa.Height)));
            Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2));

            _statusTimer = new Timer { Interval = 1000 };
            _statusTimer.Tick += (s, e) => { if (_status != null) _status.Text = _host.StatusText(); };
            _statusTimer.Start();

            Build();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
            // Other themes: a taskbar identity of their own, so the button shows the themed icon (see TaskbarIdentity).
            // Sakura keeps the normal one, whose icon (StandMate.exe's) is already Sakura.
            string theme = Theme.Current?.Id ?? ThemeIds.Sakura;
            string icon = theme == ThemeIds.Sakura ? null : AppIcon.CurrentFile();
            _taskbarIdentity = icon != null;
            if (_taskbarIdentity)
                TaskbarIdentity.Set(Handle, "VictorGordan.StandMate.Theme." + theme, icon + ",0",
                    "\"" + Application.ExecutablePath + "\"", "StandMate");
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            // The shell asks windows to clear these before they go away.
            if (_taskbarIdentity) TaskbarIdentity.Set(Handle, null, null, null, null);
            _taskbarIdentity = false;
            base.OnHandleDestroyed(e);
        }

        /// <summary>Moved to a monitor with another DPI: rebuild everything at the new scale.</summary>
        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            e.Cancel = true; // we scale ourselves
            var old = _ui;
            _ui = new Ui(e.DeviceDpiNew / 96f);
            Font = _ui.Text;
            var loc = e.SuggestedRectangle.Location;
            ClientSize = _ui.S(Width96, Height96);
            Location = loc;
            Build();
            old.Dispose();
        }

        private void Build()
        {
            SuspendLayout();
            foreach (Control c in Controls.Cast<Control>().ToList()) c.Dispose();
            _nav.Clear();
            _tip?.Dispose();
            _tip = new DarkToolTip(_ui.Small, _ui.Scale);
            BackColor = Theme.Bg;

            _content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, AutoScroll = true };
            _content.HandleCreated += (s, e) => Native.SetWindowTheme(((Control)s).Handle, "DarkMode_Explorer", null);
            _sidebar = new Panel { Dock = DockStyle.Left, Width = _ui.S(SidebarWidth), BackColor = Theme.Surface };
            Controls.Add(_content);
            Controls.Add(_sidebar);
            BuildSidebar();
            ShowPage(_page);
            ResumeLayout(true);
        }

        /// <summary>The page shown.</summary>
        public string CurrentPage => _page;

        /// <summary>
        /// Takes <paramref name="old"/>'s place (after a theme change): the same spot, drawn completely while still
        /// hidden (DWM cloaking), then shown and the old one closed, with no open or close animation, so the switch
        /// is one clean change rather than a window repainting piece by piece.
        /// </summary>
        public void ShowInPlaceOf(SettingsForm old)
        {
            bool wasActive = ActiveForm == old;
            StartPosition = FormStartPosition.Manual;
            Location = old.Location;
            int on = 1, off = 0;
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_TRANSITIONS_FORCEDISABLED, ref on, sizeof(int));
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_CLOAK, ref on, sizeof(int));
            Show();
            Refresh(); // every control painted now, while cloaked
            Native.DwmSetWindowAttribute(Handle, Native.DWMWA_CLOAK, ref off, sizeof(int));
            if (wasActive) Activate();
            if (old.IsHandleCreated)
                Native.DwmSetWindowAttribute(old.Handle, Native.DWMWA_TRANSITIONS_FORCEDISABLED, ref on, sizeof(int));
            old.Close();
        }

        /// <summary>Rebuilds the current page (e.g. after the mode or mate was changed from the tray menu).</summary>
        public void RefreshPage() => ShowPage(_page);

        public void ShowPage(string page)
        {
            if (Array.IndexOf(Pages, page) < 0) page = Pages[0];
            _page = page;
            foreach (var b in _nav) StyleNav(b, (string)b.Tag == page);
            _content.AutoScrollPosition = Point.Empty;

            _content.SuspendLayout();
            _tip.RemoveAll();
            InfoBubble.HideAll(this);
            foreach (Control c in _content.Controls.Cast<Control>().ToList()) c.Dispose();
            Control body;
            switch (page)
            {
                case "Breaks": body = BuildBreaks(); break;
                case "Mates": body = BuildMates(); break;
                case "Popup": body = BuildPopup(); break;
                case "Sensor": body = BuildSensor(); break;
                case "Stats": body = BuildStats(); break;
                case "Theme": body = BuildTheme(); break;
                case "General": body = BuildGeneral(); break;
                default: body = BuildSchedule(); break;
            }
            // Placed, not docked (a docked page would fill the width), with room around it.
            body.Location = new Point(_ui.S(PageLeft), _ui.S(PageTop));
            body.Padding = _ui.P(0, 0, 0, 28);
            _content.Controls.Add(body);
            _content.ResumeLayout(true);
        }

        // ---------------- sidebar ----------------

        private void BuildSidebar()
        {
            _sidebar.Controls.Add(new Label
            {
                Text = "StandMate", Font = _ui.Brand, ForeColor = Theme.Text, AutoSize = true, Location = new Point(_ui.S(20), _ui.S(22)),
                BackColor = Color.Transparent, // the sidebar's watermark shows behind it
            });
            _sidebar.Controls.Add(new Label
            {
                Text = "立つ ・ 座る", Font = _ui.Text, ForeColor = Theme.Accent, AutoSize = true, Location = new Point(_ui.S(22), _ui.S(56)),
                BackColor = Color.Transparent,
            });

            int y = _ui.S(104);
            foreach (var p in Pages)
            {
                var page = p;
                var b = new RoundButton(_ui)
                {
                    Text = page,
                    Tag = page,
                    Nav = true,
                    Backdrop = Theme.Surface,
                    Padding = _ui.P(18, 0, 6, 0),
                    Location = new Point(_ui.S(10), y),
                    Size = new Size(_ui.S(SidebarWidth - 20), _ui.S(38)),
                    Cursor = Cursors.Hand,
                    TabStop = false,
                };
                b.Click += (s, e) => ShowPage(page);
                _nav.Add(b);
                _sidebar.Controls.Add(b);
                y += _ui.S(42);
            }

            // The countdown, at the bottom: what StandMate is doing right now.
            _status = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Bottom,
                Height = _ui.S(72),
                Padding = _ui.P(20, 0, 12, 20),
                TextAlign = ContentAlignment.BottomLeft,
                ForeColor = Theme.Muted,
                Font = _ui.Small,
                Text = _host.StatusText(),
                UseMnemonic = false,
                BackColor = Color.Transparent,
            };
            _sidebar.Controls.Add(_status);

            _sidebar.SizeChanged += (s, e) => UpdateSidebarArt();
            UpdateSidebarArt();
        }

        /// <summary>
        /// The sidebar's watermark for the current theme (see <see cref="SidebarArt"/>), at its current size; none for
        /// themes without one. The page buttons draw it behind themselves.
        /// </summary>
        private void UpdateSidebarArt()
        {
            if (_sidebar == null || _sidebar.IsDisposed) return;
            var size = _sidebar.ClientSize;
            Bitmap art = null;
            string theme = Theme.Current?.Id ?? ThemeIds.Sakura;
            if (SidebarArt.Has(theme) && size.Width > 0 && size.Height > 0) art = SidebarArt.Render(theme, size, _ui.Scale);
            var old = _sidebarArt;
            _sidebarArt = art;
            _sidebar.BackgroundImage = art;
            _sidebar.BackgroundImageLayout = ImageLayout.None;
            foreach (var b in _nav) { b.BackdropImage = art; b.Invalidate(); }
            old?.Dispose();
        }

        private void StyleNav(RoundButton b, bool selected)
        {
            b.Selected = selected;
            b.Font = selected ? _ui.Semibold : _ui.Text;
        }

        // ---------------- pages ----------------

        /// <summary>Space between the line under a page's title and the first line of the page (px at 96 DPI).</summary>
        private const int BelowTitleLine = 17;

        /// <summary>A page: its title, a faint line, an optional intro.</summary>
        private FlowLayoutPanel Page(string title, string subtitle)
        {
            var col = _ui.Column();
            var heading = _ui.Title(title);
            heading.Margin = Padding.Empty;
            col.Controls.Add(heading);
            col.Controls.Add(_ui.Divider(ContentWidth, 14, BelowTitleLine));
            if (!string.IsNullOrEmpty(subtitle)) col.Controls.Add(_ui.Paragraph(subtitle, ContentWidth, Ui.GapGroup));
            return col;
        }

        /// <summary>A faint line between two groups of rows.</summary>
        private Control GroupDivider() => _ui.Divider(ContentWidth, Ui.GapGroup - Ui.GapRow, Ui.GapGroup);

        /// <summary>A row and the note under it: the note sits close to its row, the next row a row's gap below.</summary>
        private void AddWithNote(FlowLayoutPanel col, Control row, TextBlock note)
        {
            row.Margin = new Padding(row.Margin.Left, row.Margin.Top, row.Margin.Right, _ui.S(Ui.GapTight));
            col.Controls.Add(row);
            col.Controls.Add(Indent(note, Ui.GapRow));
        }

        /// <summary>A check box with an ⓘ after it.</summary>
        private Control WithInfo(CheckBox check, string info)
        {
            var i = _ui.Info(info, check.GetPreferredSize(Size.Empty).Height);
            i.Margin = new Padding(0, check.Margin.Top, 0, 0);
            var row = _ui.Row(check, i);
            row.Margin = Padding.Empty;
            return row;
        }

        /// <summary>A check box beside a field name: centred on the row, level with the name.</summary>
        private T Level<T>(T c) where T : Control
        {
            int top = Math.Max(0, (_ui.S(Ui.RowHeight) - c.GetPreferredSize(Size.Empty).Height) / 2);
            c.Margin = new Padding(c.Margin.Left, top, c.Margin.Right, c.Margin.Bottom);
            return c;
        }

        /// <summary>An ⓘ at the end of a row of controls, as tall as they are.</summary>
        private InfoIcon RowInfo(string info) => _ui.Info(info, _ui.S(Ui.RowHeight));

        private TextBlock Field(string text) => _ui.Field(text, FieldWidth);

        private Control Indent(Control c, int bottom = Ui.GapRow)
        {
            c.Margin = new Padding(_ui.S(FieldWidth), 0, 0, _ui.S(bottom));
            return c;
        }

        /// <summary>A muted line of text under a row, wrapped to the space beside the field names.</summary>
        private TextBlock Note(string text = "") => _ui.Paragraph(text, ContentWidth - FieldWidth, Ui.GapRow);

        private void ScheduleChanged() => _host.SettingsChanged(true);

        private Control BuildSchedule()
        {
            var s = _host.Settings;
            var col = Page("Schedule", "How StandMate cycles you between sitting and standing.");

            var combo = _ui.Combo(220);
            foreach (var m in ModeInfo.All) combo.Items.Add(m.Name);
            combo.SelectedIndex = Math.Max(0, Array.FindIndex(ModeInfo.All, m => m.Id == s.Mode));
            var desc = Note(ModeInfo.Get(s.Mode).Description);
            var detail = _ui.Column();

            AddWithNote(col, _ui.Row(Field("Mode"), combo), desc);
            col.Controls.Add(detail);
            col.Controls.Add(GroupDivider());
            BuildStartWith(col);
            BuildAway(col);

            BuildModeDetail(detail, s.Mode);
            combo.SelectedIndexChanged += (o, e) =>
            {
                s.Mode = ModeInfo.All[combo.SelectedIndex].Id;
                desc.Text = ModeInfo.All[combo.SelectedIndex].Description;
                ScheduleChanged();
                detail.SuspendLayout();
                foreach (Control c in detail.Controls.Cast<Control>().ToList()) c.Dispose();
                BuildModeDetail(detail, s.Mode);
                detail.ResumeLayout(true);
            };
            return col;
        }

        private void BuildModeDetail(FlowLayoutPanel p, string mode)
        {
            var s = _host.Settings;
            switch (mode)
            {
                case ModeIds.Sequence:
                {
                    var tb = _ui.TextBox(s.Sequence, 360);
                    var msg = Note();
                    void Validate(bool apply)
                    {
                        if (SequenceParser.TryParse(tb.Text, out var steps, out var err))
                        {
                            msg.ForeColor = Theme.Muted;
                            msg.Text = $"{steps.Count} steps · {steps.Sum(x => x.Minutes)} min per loop";
                            if (apply) { s.Sequence = tb.Text.Trim(); ScheduleChanged(); }
                        }
                        else
                        {
                            msg.ForeColor = Theme.Error;
                            msg.Text = err;
                        }
                    }
                    tb.TextChanged += (o, e) => Validate(true);
                    Validate(false);
                    AddWithNote(p, _ui.Row(Field("Steps"), tb,
                        RowInfo("Example: sit 30, stand 10, sit 50, stand 10. It loops forever.")), msg);
                    break;
                }
                case ModeIds.Clock:
                {
                    var hint = Note();
                    void Hint() => hint.Text = $"Stand at :{s.ClockStandAt:00}, sit again at :{(s.ClockStandAt + s.ClockStandFor) % 60:00}, every hour.";
                    var at = _ui.Number(0, 59, s.ClockStandAt, 5, "", v => { s.ClockStandAt = v; Hint(); ScheduleChanged(); });
                    var dur = _ui.Number(1, 55, s.ClockStandFor, 5, " min", v => { s.ClockStandFor = v; Hint(); ScheduleChanged(); });
                    p.Controls.Add(_ui.Row(Field("Stand at"), at, _ui.Label("minutes past the hour", muted: true)));
                    Hint();
                    AddWithNote(p, _ui.Row(Field("Stand for"), dur), hint);
                    break;
                }
                case ModeIds.Progressive:
                {
                    NumberBox start = null, max = null;
                    var sit = _ui.Number(1, 600, s.ProgSit, 5, " min", v => { s.ProgSit = v; ScheduleChanged(); });
                    start = _ui.Number(1, 600, s.ProgStandStart, 1, " min", v =>
                    {
                        s.ProgStandStart = v;
                        if (s.ProgStandMax < v) { s.ProgStandMax = v; max.SetSilently(v); }
                        ScheduleChanged();
                    });
                    var step = _ui.Number(0, 120, s.ProgStandStep, 1, " min", v => { s.ProgStandStep = v; ScheduleChanged(); });
                    max = _ui.Number(1, 600, s.ProgStandMax, 5, " min", v =>
                    {
                        s.ProgStandMax = v;
                        if (s.ProgStandStart > v) { s.ProgStandStart = v; start.SetSilently(v); }
                        ScheduleChanged();
                    });
                    p.Controls.Add(_ui.Row(Field("Sit"), sit));
                    p.Controls.Add(_ui.Row(Field("Stand from"), start, _ui.Label("up to", muted: true), max));
                    p.Controls.Add(_ui.Row(Field("Grow by"), step, _ui.Label("each cycle", muted: true),
                        RowInfo("Standing time starts over every day.")));
                    break;
                }
                case ModeIds.Random:
                {
                    p.Controls.Add(RangeRow("Sit", s.RandSitMin, s.RandSitMax, (a, b) => { s.RandSitMin = a; s.RandSitMax = b; }));
                    var stand = RangeRow("Stand", s.RandStandMin, s.RandStandMax, (a, b) => { s.RandStandMin = a; s.RandStandMax = b; });
                    stand.Controls.Add(RowInfo("Each phase picks a random length in its range."));
                    p.Controls.Add(stand);
                    break;
                }
                default:
                {
                    var sit = _ui.Number(1, 600, s.FixedSit, 5, " min", v => { s.FixedSit = v; ScheduleChanged(); });
                    var stand = _ui.Number(1, 600, s.FixedStand, 5, " min", v => { s.FixedStand = v; ScheduleChanged(); });
                    p.Controls.Add(_ui.Row(Field("Sit"), sit));
                    p.Controls.Add(_ui.Row(Field("Stand"), stand));
                    var presets = _ui.Row(Field("Presets"));
                    foreach (var (a, b) in new[] { (45, 15), (30, 30), (50, 10), (20, 10) })
                    {
                        var preset = _ui.Button($"{a} / {b}", (o, e) =>
                        {
                            s.FixedSit = a; s.FixedStand = b;
                            sit.SetSilently(a); stand.SetSilently(b);
                            ScheduleChanged();
                        });
                        _tip.SetToolTip(preset, $"Sit {a} min, then stand {b} min");
                        presets.Controls.Add(preset);
                    }
                    p.Controls.Add(presets);
                    break;
                }
            }
        }

        /// <summary>"Start with: [Sitting] [Standing]", used at startup and after sleep/hibernate.</summary>
        private void BuildStartWith(FlowLayoutPanel col)
        {
            var s = _host.Settings;
            RoundButton sit = null, stand = null;
            void Sync()
            {
                foreach (var (b, on) in new[] { (sit, s.StartPhase == Phase.Sit), (stand, s.StartPhase == Phase.Stand) })
                {
                    b.Accent = on;
                    b.Font = on ? _ui.Semibold : _ui.Text;
                }
            }
            void Pick(string value)
            {
                if (s.StartWith == value) return;
                s.StartWith = value;
                Sync();
                _host.SettingsChanged(false); // takes effect at the next startup / wake
            }
            sit = _ui.Button("座  Sitting", (o, e) => Pick("sit"));
            stand = _ui.Button("立  Standing", (o, e) => Pick("stand"));
            Sync();
            col.Controls.Add(_ui.Row(Field("Start with"), sit, stand, RowInfo(
                "Each time Windows starts or wakes from sleep/hibernation, a fresh cycle begins with this. " +
                "On the clock follows the clock instead.")));
        }

        /// <summary>The "Away" section: pause on inactivity, after how long, and rewind vs. plain pause.</summary>
        private void BuildAway(FlowLayoutPanel col)
        {
            var s = _host.Settings;
            var minutes = _ui.Number(1, 120, s.AwayMinutes, 1, " min", v => { s.AwayMinutes = v; _host.SettingsChanged(false); });
            var how = _ui.Combo(330);
            how.Items.Add("Rewind to my last input, then pause");
            how.Items.Add("Just pause (the idle minutes count)");
            how.SelectedIndex = s.AwayRewind ? 0 : 1;
            how.SelectedIndexChanged += (o, e) => { s.AwayRewind = how.SelectedIndex == 0; _host.SettingsChanged(false); };

            var afterRow = _ui.Row(_ui.Label("after", muted: true), minutes, _ui.Label("with no mouse or keyboard input", muted: true));
            var howRow = _ui.Row(how);
            // Under the check box's text (box 16 + its gap 10), like options that belong to it.
            afterRow.Margin = new Padding(_ui.S(FieldWidth + 26), 0, 0, _ui.S(Ui.GapRow));
            howRow.Margin = new Padding(_ui.S(FieldWidth + 26), 0, 0, _ui.S(Ui.GapRow));
            afterRow.Visible = howRow.Visible = s.PauseWhenAway;

            var check = _ui.Check("Pause the countdown when I'm away", s.PauseWhenAway, v =>
            {
                s.PauseWhenAway = v;
                afterRow.Visible = howRow.Visible = v;
                _host.SettingsChanged(false);
            });
            col.Controls.Add(_ui.Row(Field("Away"), Level(check)));
            col.Controls.Add(afterRow);
            col.Controls.Add(howRow);
        }

        private Control BuildBreaks()
        {
            var s = _host.Settings;
            var col = Page("Breaks", "Every now and then, step away from the desk for a few minutes.");

            var detail = _ui.Column();
            detail.Visible = s.Breaks;
            var check = _ui.Check("Remind me to take breaks", s.Breaks, v =>
            {
                s.Breaks = v;
                detail.Visible = v;
                _host.SettingsChanged(false);
            });
            col.Controls.Add(_ui.Row(Field("Breaks"), Level(check)));
            col.Controls.Add(detail);

            // Mode, like on the Schedule page: the drop-down picks how breaks come, the rows below follow it.
            var modes = new[]
            {
                (Id: BreakEveryIds.Minutes, Name: "Every few minutes", Description: "A break after a set amount of sitting and standing."),
                (Id: BreakEveryIds.Switches, Name: "Every few switches", Description: "Every so many switches, one becomes a break."),
            };
            var combo = _ui.Combo(220);
            foreach (var m in modes) combo.Items.Add(m.Name);
            combo.SelectedIndex = s.BreakEvery == BreakEveryIds.Switches ? 1 : 0;
            var desc = Note(modes[combo.SelectedIndex].Description);
            var modeDetail = _ui.Column();
            AddWithNote(detail, _ui.Row(Field("Mode"), combo), desc);
            detail.Controls.Add(modeDetail);

            BuildBreakModeDetail(modeDetail);
            combo.SelectedIndexChanged += (o, e) =>
            {
                s.BreakEvery = modes[combo.SelectedIndex].Id;
                desc.Text = modes[combo.SelectedIndex].Description;
                _host.SettingsChanged(false);
                modeDetail.SuspendLayout();
                foreach (Control c in modeDetail.Controls.Cast<Control>().ToList()) c.Dispose();
                BuildBreakModeDetail(modeDetail);
                modeDetail.ResumeLayout(true);
            };
            return col;
        }

        /// <summary>The rows for the selected break mode: how often, how long, and how it works.</summary>
        private void BuildBreakModeDetail(FlowLayoutPanel p)
        {
            var s = _host.Settings;
            var hint = Note();
            string away = s.PauseWhenAway ? " Being away for at least a break's length counts as one." : "";
            if (s.BreakEvery == BreakEveryIds.Switches)
            {
                void Hint() => hint.Text = (s.BreakSwitches == 1 ? "Every switch" : $"Every {Ordinal(s.BreakSwitches)} switch") +
                    " between sitting and standing becomes a break. When it's over, you switch." + away;
                var n = _ui.Number(1, 20, s.BreakSwitches, 1, "", v => { s.BreakSwitches = v; Hint(); _host.SettingsChanged(false); });
                p.Controls.Add(_ui.Row(Field("Every"), n, _ui.Label("switches", muted: true)));
                Hint();
            }
            else
            {
                var n = _ui.Number(10, 600, s.BreakMinutes, 5, " min", v => { s.BreakMinutes = v; _host.SettingsChanged(false); });
                p.Controls.Add(_ui.Row(Field("Every"), n, _ui.Label("of sitting and standing", muted: true)));
                hint.Text = "Pauses don't count. The sit/stand countdown waits during the break, and a break that falls " +
                            "close to a switch takes its place." + away;
            }
            AddWithNote(p, _ui.Row(Field("Length"),
                _ui.Number(1, 60, s.BreakLength, 1, " min", v => { s.BreakLength = v; _host.SettingsChanged(false); })), hint);
        }

        private static string Ordinal(int n)
        {
            if (n % 100 >= 11 && n % 100 <= 13) return n + "th";
            switch (n % 10)
            {
                case 1: return n + "st";
                case 2: return n + "nd";
                case 3: return n + "rd";
                default: return n + "th";
            }
        }

        private Control RangeRow(string label, int min, int max, Action<int, int> set)
        {
            NumberBox lo = null, hi = null;
            lo = _ui.Number(1, 600, min, 5, " min", v =>
            {
                if (hi.Value < v) hi.SetSilently(v);
                set(v, hi.Value); ScheduleChanged();
            });
            hi = _ui.Number(1, 600, max, 5, " min", v =>
            {
                if (lo.Value > v) lo.SetSilently(v);
                set(lo.Value, v); ScheduleChanged();
            });
            return _ui.Row(Field(label), lo, _ui.Label("to", muted: true), hi);
        }

        private Control BuildMates()
        {
            var col = Page("Mates", _host.Settings.Breaks
                ? "A mate is a GIF + sound for standing up, another pair for sitting down, and one each for the start and end of a break."
                : "A mate is a GIF + sound for standing up, and another pair for sitting down.");

            var list = new ListBox
            {
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = _ui.S(Ui.RowHeight + 4),
                Size = _ui.S(320, 252),
                BackColor = Theme.Surface,
                ForeColor = Theme.Text,
                Font = _ui.Text,
                BorderStyle = BorderStyle.None,
                IntegralHeight = false,
                Margin = _ui.P(0, 0, Ui.GapRow, 0),
            };
            list.DrawItem += (o, e) => DrawMateItem(list, e);
            list.HandleCreated += (o, e) => Native.SetWindowTheme(list.Handle, "DarkMode_Explorer", null);
            // Rounded corners, like every other box.
            list.SizeChanged += (o, e) =>
            {
                using (var path = Theme.RoundedRect(new RectangleF(0, 0, list.Width, list.Height), _ui.S(Ui.Radius)))
                {
                    var old = list.Region;
                    list.Region = new Region(path);
                    old?.Dispose();
                }
            };

            void Fill(string selectId = null)
            {
                list.BeginUpdate();
                list.Items.Clear();
                foreach (var m in _host.Mates) list.Items.Add(m);
                string want = selectId ?? _host.ActiveMate?.Id;
                for (int i = 0; i < list.Items.Count; i++)
                    if (((Mate)list.Items[i]).Id == want) list.SelectedIndex = i;
                if (list.SelectedIndex < 0 && list.Items.Count > 0) list.SelectedIndex = 0;
                list.EndUpdate();
            }
            Mate Selected() => list.SelectedItem as Mate;
            void Use()
            {
                if (Selected() == null) return;
                _host.SetActiveMate(Selected().Id);
                list.Invalidate();
            }

            var buttons = _ui.Column();
            Button Wide(string text, EventHandler click, bool accent = false)
            {
                var b = _ui.Button(text, click, accent);
                b.AutoSize = false;
                b.Size = _ui.S(140, Ui.RowHeight);
                b.Margin = Padding.Empty;
                return b;
            }

            buttons.Controls.Add(Wide("Use this mate", (o, e) => Use(), accent: true));
            buttons.Controls.Add(Wide("New…", (o, e) =>
            {
                var m = MateStore.Create("New mate");
                if (EditMate(m, isNew: true)) { _host.ReloadMates(); Fill(m.Id); }
            }));
            buttons.Controls.Add(Wide("Edit…", (o, e) =>
            {
                if (Selected() == null) return;
                var m = MateStore.Load(Selected().Folder);
                if (m != null && EditMate(m, isNew: false)) { _host.ReloadMates(); Fill(m.Id); }
            }));
            buttons.Controls.Add(Wide("Duplicate", (o, e) =>
            {
                if (Selected() == null) return;
                try
                {
                    var copy = MateStore.Duplicate(Selected());
                    _host.ReloadMates();
                    Fill(copy?.Id);
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "StandMate"); }
            }));
            buttons.Controls.Add(Wide("Delete", (o, e) =>
            {
                var m = Selected();
                if (m == null) return;
                if (_host.Mates.Count <= 1)
                {
                    MessageBox.Show(this, "Keep at least one mate.", "StandMate", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (MessageBox.Show(this, $"Delete \"{m.Name}\" and its files?", "StandMate",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                try { MateStore.Delete(m); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "StandMate"); }
                _host.ReloadMates();
                Fill();
            }));
            // Picks up changes made by hand in the mates folder (new folders, edited mate.json, replaced files).
            buttons.Controls.Add(Wide("Refresh", (o, e) =>
            {
                string keep = Selected()?.Id;
                _host.ReloadMates();
                Fill(keep);
                list.Invalidate();
            }));
            list.DoubleClick += (o, e) => Use();

            // The buttons spread evenly from the list's top edge to its bottom edge.
            int count = buttons.Controls.Count;
            int gap = Math.Max(_ui.S(Ui.GapTight), (list.Height - count * _ui.S(Ui.RowHeight)) / Math.Max(1, count - 1));
            for (int i = 0; i < count - 1; i++) buttons.Controls[i].Margin = new Padding(0, 0, 0, gap);

            var top = _ui.Row(list, buttons);
            top.Margin = _ui.P(0, 0, 0, Ui.GapGroup);
            col.Controls.Add(top);

            // "Preview" just wide enough for itself, so its buttons start close to it; the row below lines up with them.
            int previewWidth = TextRenderer.MeasureText("Preview", _ui.Text, Size.Empty, TextFormatFlags.NoPadding).Width + _ui.S(Ui.GapRow);
            TextBlock PreviewLabel(string text) => new TextBlock(previewWidth, previewWidth, _ui.S(Ui.RowHeight))
            {
                Text = text, Font = _ui.Text, ForeColor = Theme.Muted, Margin = Padding.Empty,
            };
            col.Controls.Add(_ui.Row(
                PreviewLabel("Preview"),
                _ui.Button("立  Stand", (o, e) => { if (Selected() != null) _host.Preview(Selected().Cue(Phase.Stand)); }),
                _ui.Button("座  Sit", (o, e) => { if (Selected() != null) _host.Preview(Selected().Cue(Phase.Sit)); }),
                _ui.Button("Open mates folder", (o, e) => OpenFolder(MateStore.Root))));
            if (_host.Settings.Breaks)
                col.Controls.Add(_ui.Row(
                    PreviewLabel(""),
                    _ui.Button("休  Break starts", (o, e) => { if (Selected() != null) _host.Preview(Selected().BreakStartCue(), repeat: false); }),
                    _ui.Button("戻  Break ends", (o, e) => { if (Selected() != null) _host.Preview(Selected().BreakEndCue(Phase.Stand)); })));

            Fill();
            return col;
        }

        private void DrawMateItem(ListBox list, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var m = (Mate)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool active = _host.ActiveMate?.Id == m.Id;
            var g = e.Graphics;
            using (var bg = new SolidBrush(selected ? Theme.Control : Theme.Surface))
                g.FillRectangle(bg, e.Bounds);

            int pad = _ui.S(12), dot = _ui.S(6);
            if (active)
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillEllipse(b, e.Bounds.Left + pad, e.Bounds.Top + (e.Bounds.Height - dot) / 2, dot, dot);
            }
            var textRect = new Rectangle(e.Bounds.Left + pad * 2, e.Bounds.Top + TextMetrics.CenterOffset(_ui.Text), e.Bounds.Width - pad * 3, e.Bounds.Height);
            TextRenderer.DrawText(g, m.Name, active ? _ui.Semibold : _ui.Text, textRect, Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (active)
                TextRenderer.DrawText(g, "in use", _ui.Small, textRect, Theme.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPadding);
        }

        private bool EditMate(Mate m, bool isNew)
        {
            using (var ed = new MateEditorForm(m, isNew, _host, _ui.Scale))
                return ed.ShowDialog(this) == DialogResult.OK;
        }

        private Control BuildPopup()
        {
            var s = _host.Settings;
            var col = Page("Popup", "Where the reminder appears, how it looks and how it sounds.");

            // Screen
            var screens = Screen.AllScreens;
            var screenCombo = _ui.Combo(250);
            for (int i = 0; i < screens.Length; i++) screenCombo.Items.Add(Screens.Describe(screens[i], i));
            bool syncing = false;
            void SyncScreen()
            {
                syncing = true;
                screenCombo.SelectedIndex = Math.Max(0, Screens.IndexOf(Screens.Find(s.ScreenDevice)));
                syncing = false;
            }
            SyncScreen();
            screenCombo.SelectedIndexChanged += (o, e) =>
            {
                if (syncing) return;
                s.ScreenDevice = screens[screenCombo.SelectedIndex].DeviceName;
                _host.SettingsChanged(false);
            };
            col.Controls.Add(_ui.Row(Field("Screen"), screenCombo, _ui.Button("Identify", (o, e) => IdentifyOverlay.ShowAll())));

            // Position: 3x3 grid + drag-to-place
            var grid = new TableLayoutPanel { ColumnCount = 3, RowCount = 3, AutoSize = true, Margin = _ui.P(0, 0, Ui.GapRow, 0), BackColor = Color.Transparent };
            var cells = new List<RoundButton>();
            var posLabel = _ui.Label("", muted: true);
            void SyncPosition()
            {
                foreach (var c in cells) c.Accent = (string)c.Tag == s.Anchor;
                posLabel.Text = s.Anchor == Anchors.Custom ? "Custom (dragged)" : Pretty(s.Anchor);
            }
            foreach (var a in Anchors.Grid)
            {
                var anchor = a;
                var cell = new RoundButton(_ui)
                {
                    Tag = anchor,
                    Size = _ui.S(34, 22),
                    Margin = _ui.P(0, 0, Ui.GapTight, Ui.GapTight),
                    Cursor = Cursors.Hand,
                    TabStop = false,
                    AccessibleName = Pretty(anchor),
                };
                _tip.SetToolTip(cell, Pretty(anchor));
                cell.Click += (o, e) => { s.Anchor = anchor; SyncPosition(); _host.SettingsChanged(false); };
                cells.Add(cell);
                grid.Controls.Add(cell);
            }
            var place = _ui.Button("Place by dragging…", (o, e) => _host.StartPlacement(() =>
            {
                if (IsDisposed) return;
                SyncPosition();
                SyncScreen();
            }));
            place.Margin = _ui.P(0, Ui.GapTight, 0, 0);
            var posCol = _ui.Column();
            posCol.Controls.Add(posLabel);
            posCol.Controls.Add(place);
            SyncPosition();
            var position = _ui.Row(Field("Position"), grid, posCol);
            position.Margin = _ui.P(0, 0, 0, Ui.GapRow - Ui.GapTight); // the grid's last cells already leave GapTight
            col.Controls.Add(position);

            // Size & sound
            col.Controls.Add(_ui.Row(Field("Width"),
                _ui.Number(160, 800, s.PopupWidth, 20, " px", v => { s.PopupWidth = v; _host.SettingsChanged(false); })));
            col.Controls.Add(BuildPopupText());
            col.Controls.Add(_ui.Row(Field("Volume"),
                _ui.Number(0, 100, s.Volume, 5, " %", v => { s.Volume = v; _host.SettingsChanged(false); }),
                _ui.Button("Test", (o, e) => _host.TestSound(_host.ActiveMate?.SoundPath(Phase.Stand)))));

            var checks = _ui.Column();
            // Reads as one sentence: "Repeat the sound every [8 s] until I click".
            var repeatEvery = _ui.Number(RepeatDelay.Min, RepeatDelay.Max, RepeatDelay.Snap(s.RepeatSeconds), 1, " s",
                v => { s.RepeatSeconds = v; _host.SettingsChanged(false); });
            repeatEvery.StepRule = RepeatDelay.Step; // type any value; −/+ go by 1 up to 10, then by 5
            repeatEvery.Width = _ui.S(104); // "60 s" at most
            var repeatCheck = Level((_ui.Check("Repeat the sound every", s.RepeatSound,
                v => { s.RepeatSound = v; _host.SettingsChanged(false); })));
            repeatCheck.Margin = new Padding(repeatCheck.Margin.Left, repeatCheck.Margin.Top, 0, 0);
            var repeat = _ui.Row(repeatCheck, repeatEvery, _ui.Label("until I click"));
            repeat.Margin = _ui.P(0, 0, 0, Ui.GapTight);
            checks.Controls.Add(repeat);
            checks.Controls.Add(WithInfo((_ui.Check("Disable reminders when in fullscreen mode", s.WaitForFullscreen,
                v => { s.WaitForFullscreen = v; _host.SettingsChanged(false); })),
                "While a game, a video or a presentation fills the screen, no popup or sound interrupts it.\n" +
                "The timer keeps running. A reminder that comes due in the meantime waits, and shows as soon as you " +
                "leave fullscreen.\n" +
                "Off by default: games are exactly when people forget to move."));
            var behaviour = _ui.Row(Field("Behaviour"), checks);
            behaviour.Margin = _ui.P(0, 0, 0, Ui.GapGroup - 5);
            col.Controls.Add(behaviour);

            col.Controls.Add(Indent(_ui.Row(
                _ui.Button("Preview popup", (o, e) => { if (_host.ActiveMate != null) _host.Preview(_host.ActiveMate.Cue(Phase.Stand)); }, accent: true)), 0));
            return col;
        }

        /// <summary>"Text: [font ▾] [size]": the popup caption's font and size. Each font is listed in itself.</summary>
        private Control BuildPopupText()
        {
            var s = _host.Settings;
            List<string> families;
            using (var installed = new System.Drawing.Text.InstalledFontCollection())
            {
                var all = installed.Families;
                families = all.Select(f => f.Name)
                    .Where(n => !string.IsNullOrEmpty(n) && !n.StartsWith("@", StringComparison.Ordinal))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                foreach (var f in all) f.Dispose();
            }
            if (!families.Contains(s.PopupFont, StringComparer.OrdinalIgnoreCase))
                families.Insert(0, s.PopupFont); // e.g. uninstalled since: show it (the popup falls back to the default)

            var fonts = new Dictionary<int, Font>();
            Font ItemFont(int i)
            {
                if (fonts.TryGetValue(i, out var f)) return f;
                try { f = ReminderPopup.CaptionFont(families[i], _ui.Text.Size); }
                catch (Exception) { f = null; }
                return fonts[i] = f;
            }

            var combo = _ui.Combo(220, ItemFont);
            combo.MaxVisibleItems = 12;
            combo.Items.AddRange(families);
            combo.SelectedIndex = Math.Max(0, families.FindIndex(n => string.Equals(n, s.PopupFont, StringComparison.OrdinalIgnoreCase)));
            combo.SelectedIndexChanged += (o, e) =>
            {
                s.PopupFont = families[combo.SelectedIndex];
                _host.SettingsChanged(false);
            };
            combo.Disposed += (o, e) => { foreach (var f in fonts.Values) f?.Dispose(); fonts.Clear(); };

            var size = _ui.Number(PopupText.MinSize, PopupText.MaxSize, s.PopupTextSize, 1, " px",
                v => { s.PopupTextSize = v; _host.SettingsChanged(false); });
            var reset = _ui.Button("Default", (o, e) =>
            {
                s.PopupFont = PopupText.DefaultFont;
                s.PopupTextSize = PopupText.DefaultSize;
                _host.SettingsChanged(false);
                BeginInvoke(new Action(() => { if (!IsDisposed) RefreshPage(); }));
            });
            return _ui.Row(Field("Text"), combo, size, reset);
        }

        private Control BuildSensor()
        {
            var s = _host.Settings;
            var sensor = _host.Sensor;
            var col = Page("Sensor", "A desk height sensor on USB lets StandMate see whether your desk is at sitting or standing height.");

            var detail = _ui.Column();
            detail.Visible = s.Sensor;
            IDisposable watch = null;
            void Watch(bool on)
            {
                if (on && watch == null) watch = sensor.Watch();
                else if (!on && watch != null) { watch.Dispose(); watch = null; }
            }
            col.Controls.Add(_ui.Row(Field("Sensor"), Level(_ui.Check("Use a desk height sensor", s.Sensor, v =>
            {
                s.Sensor = v;
                detail.Visible = v;
                _host.SettingsChanged(false);
                Watch(v);
            }))));
            col.Controls.Add(detail);

            // Now, Standing and Sitting together on the left, a faint line above and below them; beside them a vertical
            // gauge as tall as all three, like a ruler: higher heights higher up (so Standing is above Sitting). It
            // shows the ranges set here; the calibration dialog has the same gauge lying down.
            const int rowsWidth = ContentWidth - DeskGauge.VerticalWidth - Ui.GapInline;
            const int cellPadding = 20; // above and below each row, so the gauge beside them is about 216 px
            var rows = _ui.Column();
            var gauge = new DeskGauge(_ui, s, vertical: true) { Margin = _ui.P(Ui.GapInline + 10, cellPadding / 2, 0, 0) };
            int GaugeHeight() => rows.Height - _ui.S(cellPadding); // clear of the lines above and below
            rows.SizeChanged += (o, e) => gauge.Height = GaugeHeight(); // the status can wrap onto a second line

            // Live: what the sensor says right now.
            // The height in the theme's colour, then the rest ("· sitting height · on COM8") in the normal text colour.
            var height = new TextBlock(_ui.S(120), 0, _ui.S(Ui.RowHeight))
            {
                Font = _ui.Text, ForeColor = Theme.Accent, Margin = _ui.P(0, 0, 4, 0), Visible = false,
            };
            var status = new TextBlock(_ui.S(rowsWidth - FieldWidth), 0, _ui.S(Ui.RowHeight))
            {
                Font = _ui.Text, ForeColor = Theme.Text, Margin = Padding.Empty,
            };
            var nowRow = _ui.Row(Field("Now"), height, status);
            rows.Controls.Add(nowRow);

            // Port: found automatically (the ESP32 board), or picked.
            var port = _ui.Combo(240);
            var ports = new List<string>();
            bool filling = false;
            void FillPorts()
            {
                filling = true;
                port.Items.Clear();
                ports.Clear();
                port.Items.Add("Find it automatically");
                foreach (var p in DeskSensor.ListPorts())
                {
                    ports.Add(p.Port);
                    port.Items.Add(p.Esp32 ? $"{p.Port} · ESP32 board" : p.Port);
                }
                if (s.SensorPort != null && !ports.Contains(s.SensorPort, StringComparer.OrdinalIgnoreCase))
                {
                    ports.Add(s.SensorPort);
                    port.Items.Add($"{s.SensorPort} · not plugged in");
                }
                int i = s.SensorPort == null ? -1 : ports.FindIndex(p => string.Equals(p, s.SensorPort, StringComparison.OrdinalIgnoreCase));
                port.SelectedIndex = i + 1;
                port.Invalidate();
                filling = false;
            }
            FillPorts();
            port.Opening += (o, e) => FillPorts();
            port.SelectedIndexChanged += (o, e) =>
            {
                if (filling) return;
                s.SensorPort = port.SelectedIndex <= 0 ? null : ports[port.SelectedIndex - 1];
                _host.SettingsChanged(false);
            };
            detail.Controls.Add(_ui.Row(Field("Port"), port));

            // Ranges, in cm with one decimal (stored in mm).
            NumberBox sitLo = null, sitHi = null, standLo = null, standHi = null;
            void Ranges(Action set)
            {
                set();
                _host.SettingsChanged(false); // clamps them so they don't overlap
                sitLo.SetSilently(s.SitMinMm); sitHi.SetSilently(s.SitMaxMm);
                standLo.SetSilently(s.StandMinMm); standHi.SetSilently(s.StandMaxMm);
                gauge.Invalidate();
            }
            NumberBox Cm(int value, Action<int> set) =>
                _ui.Number(SensorRange.RangeMinMm, SensorRange.RangeMaxMm, value, 10, " cm", v => Ranges(() => set(v)), decimals: 1);
            sitLo = Cm(s.SitMinMm, v => s.SitMinMm = v);
            sitHi = Cm(s.SitMaxMm, v => { s.SitMaxMm = v; if (s.SitMinMm > v) s.SitMinMm = v; });
            standLo = Cm(s.StandMinMm, v => { s.StandMinMm = v; if (s.StandMaxMm < v) s.StandMaxMm = v; });
            standHi = Cm(s.StandMaxMm, v => s.StandMaxMm = v);
            var standing = _ui.Row(Field("Standing"), standLo, _ui.Label("to", muted: true), standHi, RowInfo(
                "Heights as your desk's display shows them. Anything in between " +
                "counts as neither, e.g. while the desk is moving. The desk has to stay in a range for a moment before " +
                "it counts."));
            var sitting = _ui.Row(Field("Sitting"), sitLo, _ui.Label("to", muted: true), sitHi);
            rows.Controls.Add(standing);
            rows.Controls.Add(sitting);
            nowRow.Margin = standing.Margin = sitting.Margin = _ui.P(0, cellPadding, 0, cellPadding);
            gauge.Height = rows.GetPreferredSize(Size.Empty).Height - _ui.S(cellPadding);
            var block = _ui.Row(rows, gauge);
            block.Margin = Padding.Empty;
            detail.Controls.Add(_ui.Divider(ContentWidth, 0, 0));
            detail.Controls.Add(block);
            detail.Controls.Add(_ui.Divider(ContentWidth, 0, Ui.GapRow));

            // Behaviour.
            var hint = Note();
            void Hint() => hint.Text =
                (s.SensorAlways
                    ? "StandMate follows your desk: raising or lowering it switches between sitting and standing, even " +
                      "without a reminder, and restarts the countdown for that. "
                    : "The sensor is only read while a reminder is on screen. ") +
                (s.SensorAutoDismiss
                    ? "A reminder goes away by itself once the desk reaches the height it asks for."
                    : "Reminders stay until you click them, as without a sensor.");
            var checks = _ui.Column();
            checks.Controls.Add(Level((_ui.Check("Sensor always reads height", s.SensorAlways, v =>
            {
                s.SensorAlways = v;
                Hint();
                _host.SettingsChanged(false);
            }))));
            checks.Controls.Add((_ui.Check("Dismiss reminders automatically by the desk's height", s.SensorAutoDismiss, v =>
            {
                s.SensorAutoDismiss = v;
                Hint();
                _host.SettingsChanged(false);
            })));
            Hint();
            AddWithNote(detail, _ui.Row(Field("Behaviour"), checks), hint);

            // Calibration.
            var calibrated = _ui.Label(s.SensorCalibrated ? "Calibrated" : "Not calibrated yet", muted: true);
            var calibration = _ui.Row(Field("Calibration"), _ui.Button("Calibrate…", (o, e) =>
            {
                using (var f = new SensorCalibrationForm(_host, _ui.Scale))
                    if (f.ShowDialog(this) == DialogResult.OK) RefreshPage();
            }), calibrated, RowInfo(
                "Makes the heights here match your desk's display. Until then they're the sensor's own distance."));
            calibration.Margin = _ui.P(0, Ui.GapGroup - Ui.GapRow, 0, 0); // a group of its own, after the behaviour note
            detail.Controls.Add(calibration);

            void Live()
            {
                if (status.IsDisposed) return;
                string text = sensor.State == SensorState.Off ? "Starting…" : sensor.StatusText();
                string cm = sensor.Height is double h ? DeskFormat.Cm(h) : null;
                bool split = cm != null && text.StartsWith(cm, StringComparison.Ordinal);
                height.Visible = split;
                if (split)
                {
                    height.Text = cm;
                    text = text.Substring(cm.Length).TrimStart(); // "· sitting height · on COM8"
                }
                status.Text = text;
                status.ForeColor = sensor.Raw.HasValue ? Theme.Text : Theme.Muted;
                gauge.Show(sensor.Height, sensor.Steady);
            }
            sensor.Changed += Live;
            col.Disposed += (o, e) => { sensor.Changed -= Live; Watch(false); };
            if (s.Sensor) Watch(true);
            Live();
            return col;
        }

        private Control BuildStats()
        {
            var s = _host.Settings;
            var stats = _host.Stats;
            var col = Page("Stats", "How long you sit, stand, take breaks and are away each day.");

            // Keep: forever, or the last year, 3 months or month.
            var keep = _ui.Combo(140);
            foreach (int m in StatsKeep.Months) keep.Items.Add(m == 0 ? "Forever" : m == 12 ? "1 year" : m == 1 ? "1 month" : $"{m} months");
            keep.SelectedIndex = Math.Max(0, Array.IndexOf(StatsKeep.Months, s.StatsKeepMonths));
            bool settingKeep = false;
            keep.SelectedIndexChanged += (o, e) =>
            {
                if (settingKeep) return;
                int months = StatsKeep.Months[Math.Max(0, keep.SelectedIndex)];
                if (months == s.StatsKeepMonths) return;
                var first = StatsKeep.FirstKept(months, stats.Store.LocalDay(DateTime.UtcNow));
                if (first.HasValue && stats.Store.HasBefore(first.Value) && MessageBox.Show(this,
                        $"Delete the days recorded before {first.Value.ToString("d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB"))}? " +
                        "This can't be undone.",
                        "Stats", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (keep.IsDisposed) return;
                        settingKeep = true;
                        keep.SelectedIndex = Math.Max(0, Array.IndexOf(StatsKeep.Months, s.StatsKeepMonths));
                        keep.Invalidate();
                        settingKeep = false;
                    }));
                    return;
                }
                s.StatsKeepMonths = months;
                _host.SettingsChanged(false); // deletes the older days
            };
            RoundButton delete = null;
            delete = _ui.Button("Delete all records…", (o, e) =>
            {
                if (MessageBox.Show(this, "Delete everything Stats has recorded? This can't be undone.", "Stats",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
                stats.DeleteAll();
                RefreshPage();
            });
            delete.Enabled = stats.Store.HasData;
            var keepRow = _ui.Row(Field("Keep"), keep, delete);

            var detail = _ui.Column();
            detail.Controls.Add(_ui.Divider(ContentWidth, Ui.GapGroup - Ui.GapRow, Ui.GapGroup));
            detail.Controls.Add(new StatsView(_ui, stats, ContentWidth));

            void Show()
            {
                keepRow.Visible = s.RecordStats || stats.Store.HasData;
                detail.Visible = s.RecordStats;
            }
            col.Controls.Add(_ui.Row(Field("Recording"), Level(WithInfo(_ui.Check("Record how long I sit and stand", s.RecordStats, v =>
            {
                s.RecordStats = v;
                _host.SettingsChanged(false);
                delete.Enabled = stats.Store.HasData;
                Show();
            }),
                "Off until you turn it on. Everything stays on this PC, in the stats folder next to your settings, and is " +
                "never sent anywhere. Turning recording off keeps what's recorded; Delete all records removes it."))));
            col.Controls.Add(keepRow);
            col.Controls.Add(detail);
            Show();
            return col;
        }

        private Control BuildTheme()
        {
            var s = _host.Settings;
            var col = Page("Theme", null);
            foreach (var p in Palette.All)
            {
                var palette = p;
                var card = new ThemeCard(_ui, palette, palette.Id == s.ThemeId)
                {
                    Size = _ui.S(300, 64),
                    Margin = _ui.P(0, 0, 0, Ui.GapRow),
                };
                card.Click += (o, e) =>
                {
                    if (s.ThemeId == palette.Id) return;
                    s.ThemeId = palette.Id;
                    _host.SettingsChanged(false); // applies the theme and redraws this window
                };
                col.Controls.Add(card);
            }
            return col;
        }

        private Control BuildGeneral()
        {
            var col = Page("General", null);
            var start = WithInfo(_ui.Check("Start StandMate when I sign in to Windows", Autostart.IsEnabled, Autostart.Set),
                "Closing this window keeps StandMate running in the tray: click the ^ arrow next to the clock to find it. " +
                "Use Quit in its menu to exit completely.");
            start.Margin = _ui.P(0, 0, 0, Ui.GapRow);
            col.Controls.Add(start);
            col.Controls.Add(_ui.Row(_ui.Button("Open settings folder", (o, e) => OpenFolder(Settings.DataDir))));

            BuildUpdates(col);

            col.Controls.Add(_ui.SectionTitle("Privacy"));
            col.Controls.Add(_ui.Paragraph(
                "No telemetry, no accounts. StandMate only goes online when you press Check for updates or Update now, " +
                "or open the version list, and then only to download from its GitHub releases.", ContentWidth));
            col.Controls.Add(_ui.Paragraph(
                "Away detection only asks Windows when the last input happened. It never sees which keys you press " +
                "or where your mouse is. Stats, if you turn them on, keep only how long you sat, stood, took breaks " +
                "and were away, on this PC.", ContentWidth, Ui.GapRow));

            col.Controls.Add(_ui.SectionTitle("Credits"));
            col.Controls.Add(_ui.Bullet("Sounds: \"Interface Sounds\" by Kenney (kenney.nl), CC0.", ContentWidth, 0));
            return col;
        }

        private void BuildUpdates(FlowLayoutPanel col)
        {
            var u = _host.Updater;
            col.Controls.Add(_ui.SectionTitle("Updates"));

            Button action;
            if (u.Stage == UpdateStage.Available)
                action = _ui.Button($"Update to {u.OfferVersion}", (o, e) => u.Install(), accent: true);
            else
                action = _ui.Button("Check for updates", (o, e) => u.Check());
            action.Enabled = !u.Busy;

            // The version in use; opening it lists older releases to go back to (fetched only then).
            _versionCombo = _ui.Combo(230);
            _versionCombo.Enabled = !u.Busy || u.Listing;
            _versionCombo.Opening += (o, e) =>
            {
                if (u.OlderVersions == null && !u.Busy && u.CanGoBack) u.ListOlderVersions();
            };
            _versionCombo.SelectedIndexChanged += (o, e) =>
            {
                if (_fillingVersions || _versionCombo.SelectedIndex <= 0) return;
                int i = _versionCombo.SelectedIndex - 1;
                var versions = u.OlderVersions;
                var list = _versionCombo;
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || list.IsDisposed) return;
                    FillVersionCombo(); // the box always shows the version in use
                    if (versions != null && i < versions.Count) ConfirmRevert(versions[i]);
                }));
            };
            FillVersionCombo();

            var row = _ui.Row(action, _versionCombo);
            if (u.Stage == UpdateStage.Downloading)
                row.Controls.Add(_ui.Button("Cancel", (o, e) => u.Cancel()));
            col.Controls.Add(row);

            _updateLabel = _ui.Paragraph(u.Stage == UpdateStage.Idle ? "" : u.Message, ContentWidth, Ui.GapRow);
            _updateLabel.Visible = u.Stage != UpdateStage.Idle;
            col.Controls.Add(_updateLabel);

            if (u.Stage == UpdateStage.Available)
            {
                if (u.OfferIsMajor)
                    col.Controls.Add(_ui.Paragraph(
                        "This is a major update: your settings and mates are kept, but the timer starts fresh.", ContentWidth, Ui.GapRow));
                else
                    col.Controls.Add(_ui.Paragraph(
                        "Your settings, mates and the current timer are kept.", ContentWidth, Ui.GapRow));
                if (!string.IsNullOrWhiteSpace(u.Offer.Notes))
                    col.Controls.Add(_ui.Paragraph(u.Offer.Notes.Trim(), ContentWidth, Ui.GapRow));
            }
        }

        /// <summary>"Version x.y.z" first, then the older versions (or what's going on with fetching them).</summary>
        private void FillVersionCombo()
        {
            var u = _host.Updater;
            _fillingVersions = true;
            try
            {
                _versionCombo.Items.Clear();
                _versionCombo.Items.Add($"Version {u.Current}");
                if (!u.CanGoBack) _versionCombo.Items.Add("Can't go back in this build");
                else if (u.Listing) _versionCombo.Items.Add("Looking for older versions…");
                else if (u.ListFailed && u.OlderVersions == null) _versionCombo.Items.Add("Couldn't get the list of versions");
                else if (u.OlderVersions?.Count == 0) _versionCombo.Items.Add("No older versions");
                else if (u.OlderVersions != null)
                    foreach (var v in u.OlderVersions) _versionCombo.Items.Add($"Go back to {v}");
                _versionCombo.SelectedIndex = 0;
                _versionCombo.Invalidate();
            }
            finally { _fillingVersions = false; }
            _shownListing = u.Listing;
            _shownVersions = u.OlderVersions;
            _shownStage = u.Stage;
        }

        private void ConfirmRevert(Version version)
        {
            var u = _host.Updater;
            if (IsDisposed || u.Busy) return;
            var answer = MessageBox.Show(this,
                $"Install StandMate {version} in place of {u.Current}? Your settings and mates are kept.\r\n\r\n" +
                "Back up your current settings and mates first? Then, when you update to " +
                $"{u.Current} or newer again, whatever {version} doesn't know about (like breaks) comes back. " +
                $"Changes you make in {version} carry over either way.\r\n\r\n" +
                "Yes: back up, then install\r\nNo: install without a backup",
                "Go back to an older version", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button1);
            if (answer == DialogResult.Cancel) return;
            u.Revert(version, backup: answer == DialogResult.Yes);
        }

        private void OnUpdateChanged()
        {
            if (IsDisposed || _page != "General") return;
            var u = _host.Updater;
            // Progress ticks only change the text; the version list fills in place (it may be open);
            // anything else rebuilds the page (buttons change).
            if (u.Stage == UpdateStage.Downloading && _updateLabel != null && !_updateLabel.IsDisposed &&
                _updateLabel.Text.StartsWith("Downloading", StringComparison.Ordinal))
                _updateLabel.Text = u.Message;
            else if (u.Stage == _shownStage && _versionCombo != null && !_versionCombo.IsDisposed &&
                     (u.Listing != _shownListing || !ReferenceEquals(u.OlderVersions, _shownVersions)))
            {
                FillVersionCombo();
                _versionCombo.Enabled = !u.Busy || u.Listing;
                _versionCombo.Reopen(); // so the open list fits its new items
            }
            else
                RefreshPage();
        }

        // ---------------- helpers ----------------

        /// <summary>
        /// A clickable preview of one theme, drawn in that theme's own colours with its tray icons. The one in use has
        /// an accent outline.
        /// </summary>
        private sealed class ThemeCard : Control
        {
            private const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
                                                  TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            private readonly Ui _ui;
            private readonly Palette _p;
            private readonly bool _selected;
            private readonly Bitmap _sit, _stand;
            private bool _hover;

            public ThemeCard(Ui ui, Palette p, bool selected)
            {
                _ui = ui; _p = p; _selected = selected;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                         ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                Cursor = selected ? Cursors.Default : Cursors.Hand;
                int icon = ui.S(26);
                _sit = TrayIcons.Render(Phase.Sit.Kanji(), p.Accent, p.Bg, icon);
                _stand = TrayIcons.Render(Phase.Stand.Kanji(), p.Accent, p.Bg, icon);
                AccessibleName = p.Name + (selected ? " (in use)" : "");
                AccessibleRole = AccessibleRole.RadioButton;
            }

            protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

            /// <summary>Pixels from the top of a line of text to its baseline (the app's fonts are pixel-sized).</summary>
            private static int Ascent(Font f) =>
                (int)Math.Round(f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style));

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float bw = _selected ? Math.Max(2f, _ui.Scale * 2f) : 1f;
                var r = new RectangleF(bw / 2, bw / 2, Width - bw - 0.5f, Height - bw - 0.5f);
                using (var path = Theme.RoundedRect(r, _ui.S(Ui.Radius + 2)))
                {
                    using (var b = new SolidBrush(_hover && !_selected ? _p.Control : _p.Surface)) g.FillPath(b, path);
                    using (var pen = new Pen(_selected ? _p.Accent : _hover ? _p.ControlHover : _p.Border, bw)) g.DrawPath(pen, path);
                }
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;

                int pad = _ui.S(16), gap = _ui.S(6);
                int iy = (Height - _sit.Height) / 2;
                g.DrawImage(_sit, pad, iy, _sit.Width, _sit.Height);
                g.DrawImage(_stand, pad + _sit.Width + gap, iy, _stand.Width, _stand.Height);

                int tx = pad + _sit.Width * 2 + gap + _ui.S(16), right = Width - pad;
                int nameH = _ui.Semibold.Height, subH = _ui.Small.Height, lineGap = _ui.S(3);
                int ty = (Height - nameH - lineGap - subH) / 2 + TextMetrics.CenterOffset(_ui.Semibold);
                TextRenderer.DrawText(g, _p.Name, _ui.Semibold, new Rectangle(tx, ty, Math.Max(0, right - tx), nameH), Theme.Text, Flags);
                // The kanji right after the name, on the same baseline, in the theme's colour.
                int kx = tx + TextRenderer.MeasureText(g, _p.Name, _ui.Semibold, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + _ui.S(8);
                int ky = ty + Ascent(_ui.Semibold) - Ascent(_ui.Small);
                TextRenderer.DrawText(g, _p.Kanji, _ui.Small, new Rectangle(kx, ky, Math.Max(0, right - kx), _ui.Small.Height), _p.Accent, Flags);
                TextRenderer.DrawText(g, _p.Description, _ui.Small,
                    new Rectangle(tx, ty + nameH + lineGap, Math.Max(0, right - tx), subH), Theme.Muted, Flags);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { _sit.Dispose(); _stand.Dispose(); }
                base.Dispose(disposing);
            }
        }

        private static string Pretty(string anchor)
        {
            switch (anchor)
            {
                case "TopLeft": return "Top left";
                case "TopRight": return "Top right";
                case "BottomLeft": return "Bottom left";
                case "BottomRight": return "Bottom right";
                default: return anchor;
            }
        }

        private static void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception) { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _host.Updater.Changed -= OnUpdateChanged;
            _statusTimer.Stop();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _statusTimer.Dispose();
                _tip?.Dispose();
                _sidebarArt?.Dispose();
                _ui?.Dispose(); // fonts last, after the controls using them are gone
            }
        }
    }
}
