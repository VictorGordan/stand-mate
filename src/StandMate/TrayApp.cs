using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using StandMate.Core;
using StandMate.Platform;
using StandMate.UI;
using Timer = System.Windows.Forms.Timer;

namespace StandMate
{
    /// <summary>
    /// The whole app lives here: a tray icon, one timer that drives the <see cref="ScheduleEngine"/>,
    /// and windows that only exist while they are on screen.
    /// </summary>
    internal sealed class TrayApp : ApplicationContext, IAppHost
    {
        private readonly bool _fast;
        private readonly Settings _settings;
        private readonly ScheduleEngine _engine;
        private readonly Timer _timer = new Timer();
        private readonly Timer _saveTimer = new Timer { Interval = 600 };
        private readonly Timer _trimTimer = new Timer { Interval = 2000 };
        private readonly NotifyIcon _tray;
        private TrayIcons _icons;
        private readonly ContextMenuStrip _menu;
        private readonly Control _invoker;
        private readonly RegisteredWaitHandle _showWait;
        private readonly UpdateController _updates;
        private readonly SensorController _sensor;
        private readonly StatsRecorder _stats;
        private readonly Timer _statsTimer = new Timer { Interval = 30000 };
        private DateTime _statsSavedUtc;
        private DateTime _statsPrunedDay;

        private List<Mate> _mates = new List<Mate>();
        private ReminderPopup _popup;
        private SettingsForm _settingsForm;
        private System.Drawing.Icon _shownIcon;
        private DateTime _lastTooltip;
        private DateTime? _timerDueUtc;                 // when the timer should next fire (sleep detection)
        private DateTime _lastFreshStart = DateTime.MinValue;

        public TrayApp(bool background, bool fast, EventWaitHandle showSignal)
        {
            _fast = fast;

            // Back from an older version: put back what it didn't keep (from the backup made when going back to it).
            bool restoredBackup = false;
            try { restoredBackup = SettingsBackup.RestoreDue(Settings.DataDir, UpdateClient.CurrentVersion).Count > 0; }
            catch (Exception ex) { Program.LogError(ex); }

            _settings = Settings.Load();
            Theme.Apply(_settings.ThemeId);

            // Each bundled mate is copied into the user's mates once (1.0–1.1 only had a yes/no flag, but the mates
            // they seeded aren't bundled any more, so starting from an empty list is safe).
            var after = MateStore.SeedDefaults(_settings.SeededMates ?? new string[0]);
            MateStore.RepairDefaults();   // e.g. art added to a default mate in a later version
            if (_settings.SeededMates == null || !after.SequenceEqual(_settings.SeededMates))
            {
                _settings.SeededMates = after;
                _settings.MatesSeeded = true;
                _settings.Save();
            }
            LoadMates();

            _engine = new ScheduleEngine(ModeFactory.Create(_settings), fast ? 1.0 / 60 : 1.0);
            ApplyAwaySettings();
            ApplyBreakSettings();
            _stats = new StatsRecorder(new StatsStore(StatsStore.DefaultDir));

            _invoker = new Control();
            _invoker.CreateControl();
            _ = _invoker.Handle;

            _icons = new TrayIcons();
            _menu = new ContextMenuStrip();
            DarkMenuRenderer.Style(_menu);
            _menu.Opening += (s, e) => PopulateMenu();
            _menu.Items.Add("StandMate"); // placeholder so the first Opening isn't cancelled

            _tray = new NotifyIcon { ContextMenuStrip = _menu, Text = "StandMate" };
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
            _tray.MouseMove += (s, e) => RefreshTooltip(throttle: true);

            _timer.Tick += (s, e) => Evaluate();
            _saveTimer.Tick += (s, e) => { _saveTimer.Stop(); _settings.Save(); };
            _trimTimer.Tick += (s, e) => { _trimTimer.Stop(); TrimMemory(); };
            _statsTimer.Tick += (s, e) => Record();
            ApplyStatsSettings();

            _showWait = ThreadPool.RegisterWaitForSingleObject(showSignal,
                (state, timedOut) => Post(() => ShowSettings()), null, Timeout.Infinite, false);

            // Coming back from sleep/hibernate starts a fresh cycle.
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            _updates = new UpdateController(Post, InstallUpdate);
            _sensor = new SensorController(Post, _settings);
            _sensor.PositionChanged += OnDeskPosition;
            UpdateSensorDemand();

            _tray.Visible = true;
            bool reopenSettings = false;
            if (!ContinueAfterUpdate(ref reopenSettings))
                FreshStart(); // startup counts as a fresh start too
            if (restoredBackup) _updates.ShowBackupRestored();

            if (!background || reopenSettings) ShowSettings(reopenSettings ? "General" : null);
            else TrimSoon();
        }

        /// <summary>
        /// Right after an in-app update: carry on with the timer the previous version left behind, unless it was a
        /// major update (or the snapshot is stale / for another mode), in which case it's a normal fresh start.
        /// </summary>
        private bool ContinueAfterUpdate(ref bool reopenSettings)
        {
            var snap = Handover.Take();
            if (snap == null) return false;
            reopenSettings = snap.SettingsOpen;
            if (Core.Updates.ParseVersion(snap.AppVersion) is Version from && from != UpdateClient.CurrentVersion)
                _updates.ShowJustUpdated(from.ToString());

            var now = DateTime.UtcNow;
            if (!Handover.IsUsable(snap, UpdateClient.CurrentVersion, _settings.Mode, now) || !_engine.Restore(snap, now))
                return false;

            _lastFreshStart = now; // don't treat the restart as a wake from sleep
            RefreshTray();
            if (_engine.State == RunState.Due) ShowReminder();
            Evaluate();
            return true;
        }

        /// <summary>
        /// The verified installer is ready: save everything (and back it up first if going back to an older version
        /// and the user asked for it), hand the timer over, run setup and exit.
        /// </summary>
        private void InstallUpdate(string installerPath, bool backupFirst)
        {
            _saveTimer.Stop();
            _settings.Save();
            SaveStats(stop: true);
            if (backupFirst)
            {
                try { SettingsBackup.Create(Settings.DataDir, UpdateClient.CurrentVersion); }
                catch (Exception ex)
                {
                    Program.LogError(ex);
                    try { System.IO.Directory.Delete(System.IO.Path.Combine(SettingsBackup.Root(Settings.DataDir), UpdateClient.CurrentVersion.ToString()), true); }
                    catch (Exception) { }
                    _updates.InstallAborted("Your settings couldn't be backed up, so the older version wasn't installed.");
                    return;
                }
            }
            try
            {
                var now = DateTime.UtcNow;
                var snap = _engine.Snapshot(now);
                snap.AppVersion = UpdateClient.CurrentVersion.ToString();
                snap.ModeId = _settings.Mode;
                snap.SettingsOpen = _settingsForm != null && !_settingsForm.IsDisposed;
                Handover.Write(snap);

                // Setup closes and relaunches StandMate itself; the trailing start brings it back even if setup
                // fails (a second --background launch just exits when setup already started it).
                string exe = Application.ExecutablePath;
                var psi = new ProcessStartInfo("cmd.exe",
                    $"/d /c \"\"{installerPath}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCANCEL & start \"\" \"{exe}\" --background\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                Process.Start(psi)?.Dispose();
            }
            catch (Exception ex)
            {
                Program.LogError(ex);
                try { System.IO.File.Delete(Handover.FilePath); } catch (Exception) { }
                MessageBox.Show("The update couldn't be started. Try again, or install it manually from the download page.",
                    "StandMate", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _updates.InstallAborted("The update couldn't be started.");
                return;
            }
            Quit();
        }

        // ---------------- scheduling ----------------

        private void Evaluate()
        {
            _timer.Stop();
            var now = DateTime.UtcNow;

            // Backup sleep detection (e.g. modern standby, where the power event may not arrive):
            // the timer never waits more than a minute, so firing far too late means the PC was asleep.
            var due = _timerDueUtc;
            _timerDueUtc = null;
            if (due.HasValue && now - due.Value > TimeSpan.FromMinutes(2) && WakeFreshStart()) return;
            IdleMonitor.Read(out var idle, out var lastInputTick);
            bool busy = _engine.ReminderDue(now) && _settings.WaitForFullscreen && Fullscreen.IsActive();

            var before = _engine.State;
            if (_engine.Update(now, idle, lastInputTick, busy)) ShowReminder();
            if (_engine.State != before) RefreshTray();

            var next = _engine.NextCheck(now, idle, busy);
            if (next.HasValue)
            {
                _timer.Interval = Math.Max(1, (int)Math.Ceiling(next.Value.TotalMilliseconds));
                _timer.Start();
                _timerDueUtc = now.AddMilliseconds(_timer.Interval);
            }
            Record();
        }

        // ---------------- stats ----------------

        private static readonly TimeSpan StatsSaveEvery = TimeSpan.FromMinutes(10); // and whenever a segment starts or ends

        /// <summary>
        /// Stats on: records what the app is doing now (see <see cref="Activities.Of"/>). Runs after every change of
        /// state and every 30 seconds, so time while the PC sleeps or StandMate isn't running stays empty.
        /// </summary>
        private void Record()
        {
            if (!_settings.RecordStats || _stats == null) return;
            var now = DateTime.UtcNow;
            IdleMonitor.Read(out var idle, out _);
            var awayAfter = _engine.AwayRewind ? TimeSpan.Zero : _engine.AwayThreshold;
            bool changed = _stats.Observe(now, Activities.Of(_engine, idle), idle, awayAfter);
            var today = _stats.Store.LocalDay(now);
            if (today != _statsPrunedDay) PruneStats(today); // once a day: days older than "Keep" go
            if (changed || now - _statsSavedUtc >= StatsSaveEvery) SaveStats(stop: false);
        }

        private void SaveStats(bool stop)
        {
            if (_stats == null) return;
            var now = DateTime.UtcNow;
            if (stop) _stats.Stop(now);
            _stats.Save();
            _statsSavedUtc = now;
        }

        private void PruneStats(DateTime today)
        {
            _statsPrunedDay = today;
            if (StatsKeep.FirstKept(_settings.StatsKeepMonths, today) is DateTime first && _stats.Store.HasBefore(first))
                _stats.DeleteBefore(first);
        }

        /// <summary>Recording on or off (what's recorded stays either way), and "Keep".</summary>
        private void ApplyStatsSettings()
        {
            PruneStats(_stats.Store.LocalDay(DateTime.UtcNow));
            if (_settings.RecordStats)
            {
                if (!_statsTimer.Enabled) _statsTimer.Start();
                Record();
            }
            else if (_statsTimer.Enabled)
            {
                _statsTimer.Stop();
                SaveStats(stop: true);
            }
        }

        /// <summary>A brand-new cycle with the chosen starting phase (the clock decides in "On the clock").</summary>
        private void FreshStart()
        {
            _lastFreshStart = DateTime.UtcNow;
            ClosePopup();
            bool dueNow = _engine.StartFresh(_settings.StartPhase, DateTime.UtcNow);
            RefreshTray();
            if (dueNow) ShowReminder();
            Evaluate();
        }

        /// <summary>After sleep/hibernate. Returns false when skipped (still paused by the user, or just done).</summary>
        private bool WakeFreshStart()
        {
            var now = DateTime.UtcNow;
            if (now - _lastFreshStart < TimeSpan.FromMinutes(1)) return false;
            if (_engine.State == RunState.Paused && (!_engine.PauseUntilUtc.HasValue || now < _engine.PauseUntilUtc.Value))
                return false; // respect a pause that's still in effect
            FreshStart();
            return true;
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) Post(() => WakeFreshStart());
        }

        private void ApplyAwaySettings()
        {
            _engine.PauseWhenAway = _settings.PauseWhenAway;
            _engine.AwayRewind = _settings.AwayRewind;
            // --fast: minutes become seconds (x2 so the 5-minute default is a 10 s test window)
            _engine.AwayThreshold = _fast
                ? TimeSpan.FromSeconds(_settings.AwayMinutes * 2)
                : TimeSpan.FromMinutes(_settings.AwayMinutes);
        }

        private void ApplyBreakSettings() => _engine.SetBreaks(BreakRule.From(_settings), DateTime.UtcNow);

        /// <summary>Runs a command on the engine, then re-evaluates and refreshes the tray.</summary>
        private void Do(Action<ScheduleEngine, DateTime> command)
        {
            command(_engine, DateTime.UtcNow);
            Evaluate();
            RefreshTray();
        }

        /// <summary>Shows the popup for <see cref="ScheduleEngine.Reminder"/>: a switch, a break starting, or a break ending.</summary>
        private void ShowReminder()
        {
            ClosePopup();
            ReminderPopup popup;
            switch (_engine.Reminder)
            {
                case Reminder.BreakStart:
                {
                    // The break has already started; this popup only announces it, so it doesn't nag.
                    var after = _engine.PhaseAfterBreak;
                    string skip = after != _engine.Phase ? $"Skip the break, {after.Label().ToLowerInvariant()} now" : "Skip this break";
                    popup = new ReminderPopup(PopupKind.Reminder, ActiveMate?.BreakStartCue() ?? DefaultBreak.StartCue(), _settings)
                    {
                        Repeat = false,
                        Hint = "Enjoy your break  ·  right-click to snooze or skip it",
                        MenuItems = new (string, Action)[]
                        {
                            ("Snooze 5 min", () => Snooze(5)),
                            ("Snooze 15 min", () => Snooze(15)),
                            (skip, () => Do((e, now) => e.Skip(now))),
                        },
                    };
                    break;
                }
                case Reminder.BreakEnd:
                    popup = new ReminderPopup(PopupKind.Reminder,
                        ActiveMate?.BreakEndCue(_engine.PhaseAfterBreak) ?? DefaultBreak.EndCue(_engine.PhaseAfterBreak), _settings)
                    {
                        Hint = "Click once you're back  ·  right-click for a longer break",
                        MenuItems = new (string, Action)[]
                        {
                            ("5 more minutes", () => Snooze(5)),
                            ("15 more minutes", () => Snooze(15)),
                        },
                    };
                    popup.Confirmed += () => Do((e, now) => e.Acknowledge(now));
                    break;
                default:
                    popup = new ReminderPopup(PopupKind.Reminder, MateCue(_engine.NextPhase), _settings)
                    {
                        Hint = DeskConfirms
                            ? $"{(_engine.NextPhase == Phase.Stand ? "Raise" : "Lower")} the desk, or click once you've switched  ·  right-click to snooze or skip"
                            : "Click once you've switched  ·  right-click to snooze or skip",
                        MenuItems = new (string, Action)[]
                        {
                            ("Snooze 5 min", () => Snooze(5)),
                            ("Snooze 15 min", () => Snooze(15)),
                            ("Skip this switch", () => Do((e, now) => e.Skip(now))),
                        },
                    };
                    popup.Confirmed += () => Do((e, now) => e.Acknowledge(now));
                    break;
            }
            ShowPopup(popup);
            // The desk may already be where the reminder wants it (it settled while nothing was acting on it).
            if (_sensor.Position is Phase at) Post(() => OnDeskPosition(at));
        }

        private void Snooze(int minutes) => Do((e, now) => e.Snooze(TimeSpan.FromMinutes(minutes), now));

        private Cue MateCue(Phase phase) =>
            ActiveMate?.Cue(phase) ?? new Cue { Caption = phase == Phase.Stand ? "Time to stand" : "Time to sit", Kanji = phase.Kanji() };

        private void ShowPopup(ReminderPopup popup, Action onClosed = null)
        {
            _popup = popup;
            popup.FormClosed += (s, e) =>
            {
                if (_popup == popup) _popup = null;
                onClosed?.Invoke();
                UpdateSensorDemand();
                TrimSoon();
            };
            popup.Show();
            UpdateSensorDemand();
        }

        private void ClosePopup()
        {
            var p = _popup;
            _popup = null;
            if (p != null && !p.IsDisposed) p.Close();
            UpdateSensorDemand();
        }

        // ---------------- desk height sensor ----------------

        /// <summary>The sensor is on and reminders are confirmed by the desk's height.</summary>
        private bool DeskConfirms => _settings.Sensor && _settings.SensorAutoDismiss;

        /// <summary>Reads the sensor always, or only while a reminder is up, per the settings.</summary>
        private void UpdateSensorDemand()
        {
            if (_sensor == null) return;
            _sensor.AppWants = _settings.Sensor && (_settings.SensorAlways || ReminderShowing);
        }

        /// <summary>
        /// The desk settled at a sitting or standing height. A reminder asking for exactly that is confirmed. With
        /// "always reads height", moving the desk while the timer runs switches to that phase.
        /// </summary>
        private void OnDeskPosition(Phase at)
        {
            if (!_settings.Sensor || _sensor.Calibrating) return;
            switch (_engine.State)
            {
                case RunState.Due:
                {
                    if (!_settings.SensorAutoDismiss) return;
                    bool done = _engine.Reminder == Reminder.Switch
                        ? at == _engine.NextPhase
                        // "Break's over" where the break replaced a switch: the desk at the new height means you're back.
                        : _engine.Reminder == Reminder.BreakEnd && _engine.PhaseAfterBreak != _engine.Phase && at == _engine.PhaseAfterBreak;
                    if (!done) return;
                    ClosePopup();
                    Do((e, now) => e.Acknowledge(now));
                    break;
                }
                case RunState.Running when _settings.SensorAlways && at != _engine.Phase:
                    SwitchNow(at);
                    break;
            }
        }

        private bool ReminderShowing => _popup != null && !_popup.IsDisposed && _popup.Kind == PopupKind.Reminder;

        private void SwitchNow(Phase phase)
        {
            ClosePopup();
            Do((e, now) => e.SwitchTo(phase, now));
        }

        private void TakeBreak()
        {
            ClosePopup();
            bool started = false;
            Do((e, now) => started = e.TakeBreak(now));
            if (started) ShowReminder();
        }

        private void EndBreak()
        {
            ClosePopup();
            Do((e, now) => e.EndBreak(now));
        }

        /// <summary>Pauses until Resume.</summary>
        private void Pause()
        {
            ClosePopup();
            Do((e, now) => e.Pause(now, null));
        }

        // ---------------- tray ----------------

        private void RefreshTray()
        {
            var state = _engine.State;
            System.Drawing.Icon icon;
            if (state == RunState.Break) icon = _icons.Break;
            else
            {
                // A reminder that's up shows what it asks you to do.
                var phase = state != RunState.Due ? _engine.Phase
                    : _engine.Reminder == Reminder.BreakEnd ? _engine.PhaseAfterBreak : _engine.NextPhase;
                icon = _icons.For(phase, dim: state == RunState.Paused || state == RunState.Away);
            }
            if (!ReferenceEquals(icon, _shownIcon))
            {
                _tray.Icon = icon;
                _shownIcon = icon;
            }
            RefreshTooltip(throttle: false);
        }

        private void RefreshTooltip(bool throttle)
        {
            var now = DateTime.UtcNow;
            if (throttle && (now - _lastTooltip).TotalMilliseconds < 1000) return;
            _lastTooltip = now;
            string text = "StandMate · " + StatusText();
            _tray.Text = text.Length > 63 ? text.Substring(0, 63) : text; // NotifyIcon limit
        }

        public string StatusText()
        {
            var now = DateTime.UtcNow;
            switch (_engine.State)
            {
                case RunState.Due:
                    if (_engine.Reminder == Reminder.BreakEnd) return "Break's over";
                    return _engine.NextPhase == Phase.Stand ? "Time to stand" : "Time to sit";
                case RunState.Break:
                    return $"On a break · {Format(_engine.Remaining(now))} left";
                case RunState.Paused:
                    return _engine.PauseUntilUtc.HasValue
                        ? $"Paused until {_engine.PauseUntilUtc.Value.ToLocalTime():t}"
                        : "Paused";
                case RunState.Away:
                    return $"Away · paused with {Format(_engine.Remaining(now))} left";
                default:
                    string doing = _engine.Phase == Phase.Sit ? "Sitting" : "Standing";
                    string next = _engine.Phase == Phase.Sit ? "stand" : "sit";
                    if (now >= _engine.EndUtc) return $"{doing} · {next} when you're back";
                    return $"{doing} · {next} in {Format(_engine.Remaining(now))}";
            }
        }

        /// <summary>When the next break comes, for the tray menu; null when breaks are off or not counting.</summary>
        private string NextBreakText()
        {
            if (!_settings.Breaks || _engine.OnBreak || _engine.State == RunState.Paused) return null;
            if (_engine.BreakIn(DateTime.UtcNow) is TimeSpan t) return $"Next break in {Format(t)}";
            if (_engine.SwitchesBeforeBreak is int n)
                return n == 0 ? "Next switch is a break" : $"Break after {n} more switch{(n == 1 ? "" : "es")}";
            return null;
        }

        private string Format(TimeSpan t)
        {
            if (_fast) return $"{Math.Ceiling(t.TotalSeconds)} s";
            int min = Math.Max(1, (int)Math.Ceiling(t.TotalMinutes));
            return min < 60 ? $"{min} min" : $"{min / 60} h {min % 60:00} min";
        }

        private void PopulateMenu()
        {
            foreach (var item in _menu.Items.Cast<ToolStripItem>().ToList()) item.Dispose();
            _menu.Items.Clear();

            _menu.Items.Add(new ToolStripMenuItem(StatusText()) { Enabled = false });
            if (_settings.Sensor && _sensor.Height is double h)
                _menu.Items.Add(new ToolStripMenuItem($"Desk at {DeskFormat.Cm(h)}") { Enabled = false });
            string nextBreak = NextBreakText();
            if (nextBreak != null) _menu.Items.Add(new ToolStripMenuItem(nextBreak) { Enabled = false });
            _menu.Items.Add(new ToolStripSeparator());

            if (_engine.OnBreak)
            {
                _menu.Items.Add("End break", null, (s, e) => EndBreak());
            }
            else
            {
                var target = _engine.State == RunState.Due ? _engine.NextPhase : _engine.Phase.Other();
                _menu.Items.Add($"{target.Label()} now", null, (s, e) => SwitchNow(target));
                if (_settings.Breaks && _engine.State != RunState.Paused)
                    _menu.Items.Add("Take a break now", null, (s, e) => TakeBreak());
            }

            var mode = Sub("Mode");
            foreach (var m in ModeInfo.All)
            {
                var id = m.Id;
                mode.DropDownItems.Add(new ToolStripMenuItem(m.Name, null, (s, e) =>
                {
                    _settings.Mode = id;
                    SettingsChanged(true);
                    RefreshSettingsWindow();
                }) { Checked = _settings.Mode == id });
            }
            _menu.Items.Add(mode);

            var mate = Sub("Mate");
            var active = ActiveMate;
            foreach (var m in _mates)
            {
                var id = m.Id;
                mate.DropDownItems.Add(new ToolStripMenuItem(m.Name, null, (s, e) =>
                {
                    SetActiveMate(id);
                    RefreshSettingsWindow();
                }) { Checked = active?.Id == id });
            }
            _menu.Items.Add(mate);

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("Quit", null, (s, e) => Quit());

            // Pause (until Resume) and Settings, as icons along the bottom.
            _menu.Items.Add(new ToolStripSeparator());
            var pause = _engine.State == RunState.Paused
                ? (MenuIcon.Resume, "Resume", (Action)(() => Do((en, now) => en.Resume(now))))
                : (MenuIcon.Pause, "Pause", (Action)Pause);
            MenuIconBar.AddTo(_menu, pause, (MenuIcon.Settings, "Settings", () => ShowSettings()));
        }

        private void RefreshSettingsWindow()
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed) _settingsForm.RefreshPage();
        }

        private ToolStripMenuItem Sub(string text)
        {
            var item = new ToolStripMenuItem(text);
            item.DropDown.Renderer = _menu.Renderer;
            return item;
        }

        // ---------------- windows ----------------

        private void ShowSettings(string page = null)
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                if (_settingsForm.WindowState == FormWindowState.Minimized) _settingsForm.WindowState = FormWindowState.Normal;
                if (page != null) _settingsForm.ShowPage(page);
                _settingsForm.Activate();
                return;
            }
            _settingsForm = NewSettingsForm(page);
            _settingsForm.Show();
            _settingsForm.Activate();
        }

        private SettingsForm NewSettingsForm(string page)
        {
            var form = new SettingsForm(this, page);
            form.FormClosed += (s, e) => { if (_settingsForm == s) _settingsForm = null; TrimSoon(); };
            return form;
        }

        /// <summary>
        /// The theme changed while the settings window is open: a new window in the new theme takes its place, on the
        /// same page and spot, shown only once it's fully drawn, so nothing flickers. (A new window is also what gives
        /// the taskbar button the new theme's icon.)
        /// </summary>
        private void SwapSettingsWindow()
        {
            var old = _settingsForm;
            if (old == null || old.IsDisposed) return;
            if (!old.Visible || old.WindowState == FormWindowState.Minimized)
            {
                old.Close();
                return;
            }
            _settingsForm = NewSettingsForm(old.CurrentPage);
            _settingsForm.ShowInPlaceOf(old);
        }

        private void Quit()
        {
            _saveTimer.Stop();
            _settings.Save();
            SaveStats(stop: true);
            ClosePopup();
            _settingsForm?.Close();
            _sensor.Dispose();
            _tray.Visible = false;
            ExitThread();
        }

        private void Post(Action a)
        {
            try { if (_invoker.IsHandleCreated) _invoker.BeginInvoke(a); }
            catch (InvalidOperationException) { }
        }

        private void TrimSoon()
        {
            _trimTimer.Stop();
            _trimTimer.Start();
        }

        /// <summary>Hands memory from closed windows/GIFs back to Windows so the tray app stays small.</summary>
        private static void TrimMemory()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            try { Native.SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1)); }
            catch (Exception) { }
        }

        // ---------------- IAppHost ----------------

        public Settings Settings => _settings;
        public UpdateController Updater => _updates;
        public SensorController Sensor => _sensor;
        public StatsRecorder Stats => _stats;
        public IReadOnlyList<Mate> Mates => _mates;
        public Mate ActiveMate => _mates.FirstOrDefault(m => m.Id == _settings.MateId) ?? _mates.FirstOrDefault();

        public void SettingsChanged(bool scheduleChanged)
        {
            _settings.Normalize();
            if (_settings.ThemeId != Theme.Current.Id) ApplyTheme();
            ApplyAwaySettings();
            ApplyBreakSettings();
            ApplyStatsSettings();
            _sensor.SettingsChanged();
            UpdateSensorDemand();
            if (scheduleChanged) Do((e, now) => e.SetMode(ModeFactory.Create(_settings), now));
            else Evaluate();
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        /// <summary>Switches to the chosen theme: new tray icons, and the settings window redraws in it.</summary>
        private void ApplyTheme()
        {
            Theme.Apply(_settings.ThemeId);
            var old = _icons;
            _icons = new TrayIcons();
            RefreshTray();
            old.Dispose();
            if (_settingsForm != null && !_settingsForm.IsDisposed)
                Post(SwapSettingsWindow); // after the click that changed it, which a control of the old window is handling
        }

        public void SetActiveMate(string id)
        {
            _settings.MateId = id;
            SettingsChanged(false);
        }

        public void ReloadMates() => LoadMates();

        private void LoadMates()
        {
            _mates = MateStore.LoadAll();
            if (_mates.Count > 0 && _mates.All(m => m.Id != _settings.MateId))
            {
                _settings.MateId = _mates[0].Id;
                _settings.Save();
            }
        }

        public void Preview(Cue cue, bool repeat = true)
        {
            if (ReminderShowing) return; // never hide a real reminder behind a preview
            ClosePopup();
            ShowPopup(new ReminderPopup(PopupKind.Preview, cue, _settings) { Repeat = repeat && _settings.RepeatSound });
        }

        public void StartPlacement(Action done)
        {
            if (ReminderShowing) return;
            ClosePopup();
            var popup = new ReminderPopup(PopupKind.Placement, MateCue(Phase.Stand), _settings);
            popup.PlacementSaved += bounds =>
            {
                var screen = Screen.FromRectangle(bounds);
                Screens.ToFraction(bounds, screen, out double fx, out double fy);
                _settings.ScreenDevice = screen.DeviceName;
                _settings.Anchor = Anchors.Custom;
                _settings.CustomX = fx;
                _settings.CustomY = fy;
                SettingsChanged(false);
            };
            ShowPopup(popup, done);
        }

        public void TestSound(string path)
        {
            if (ReminderShowing) return;
            Audio.Play(path, _settings.Volume);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                _showWait.Unregister(null);
                _sensor.Dispose();
                _timer.Dispose();
                _saveTimer.Dispose();
                _trimTimer.Dispose();
                _statsTimer.Dispose();
                Audio.Stop();
                _tray.Visible = false;
                _tray.Dispose();
                _menu.Dispose();
                _icons.Dispose();
                _invoker.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
