using System;
using System.IO;
using System.Runtime.Serialization;

namespace StandMate.Core
{
    public static class ModeIds
    {
        public const string Fixed = "fixed";
        public const string Sequence = "sequence";
        public const string Clock = "clock";
        public const string Progressive = "progressive";
        public const string Random = "random";
    }

    public static class BreakEveryIds
    {
        public const string Minutes = "minutes";
        public const string Switches = "switches";
    }

    public static class ThemeIds
    {
        public const string Sakura = "sakura";
        public const string Minty = "minty";
        public const string Lavender = "lavender";
        public const string Sky = "sky";
        public const string Lemon = "amber"; // the theme was called Amber at first; the saved id stays, so people keep it
        public static readonly string[] All = { Sakura, Minty, Lavender, Sky, Lemon };
    }

    public static class PopupText
    {
        public const string DefaultFont = "Segoe UI Semibold";
        public const int DefaultSize = 13;   // logical px
        public const int MinSize = 9;
        public const int MaxSize = 48;
    }

    /// <summary>The pause before a reminder's sound plays again ("repeat the sound"), in seconds.</summary>
    public static class RepeatDelay
    {
        public const int Min = 1, Max = 60;

        /// <summary>The pause before this was a setting.</summary>
        public const int Default = 8;

        /// <summary>Any whole second from <see cref="Min"/> to <see cref="Max"/>; anything not set (0) is the default.</summary>
        public static int Snap(int seconds) => seconds <= 0 ? Default : Math.Min(Max, seconds);

        /// <summary>
        /// One step up (+1) or down (−1) from <paramref name="seconds"/>: by 1 up to 10, by 5 (to the next multiple of 5)
        /// above it. E.g. 9 → 10 → 15 → 20, and 12 → 10 going down, 12 → 15 going up.
        /// </summary>
        public static int Step(int seconds, int direction)
        {
            int v = direction > 0
                ? (seconds < 10 ? seconds + 1 : (seconds / 5 + 1) * 5)
                : (seconds <= 10 ? seconds - 1 : seconds % 5 == 0 ? seconds - 5 : seconds / 5 * 5);
            return Math.Max(Min, Math.Min(Max, v));
        }
    }

    public static class SensorRange
    {
        /// <summary>The sitting and standing ranges stay within these (mm); the gauges show exactly this span.</summary>
        public const int RangeMinMm = 300, RangeMaxMm = 1700;

        public const int MinMm = 300;   // the settings' sitting/standing ranges stay within these
        public const int MaxMm = 2000;
    }

    public static class Anchors
    {
        public const string Custom = "Custom";
        public static readonly string[] Grid =
        {
            "TopLeft", "Top", "TopRight",
            "Left", "Center", "Right",
            "BottomLeft", "Bottom", "BottomRight",
        };
    }

    /// <summary>User settings, stored as %APPDATA%\StandMate\settings.json. All durations are minutes.</summary>
    [DataContract]
    public sealed class Settings
    {
        // Schedule
        [DataMember(Name = "mode")] public string Mode;
        [DataMember(Name = "fixedSit")] public int FixedSit;
        [DataMember(Name = "fixedStand")] public int FixedStand;
        [DataMember(Name = "sequence")] public string Sequence;
        [DataMember(Name = "clockStandAt")] public int ClockStandAt;
        [DataMember(Name = "clockStandFor")] public int ClockStandFor;
        [DataMember(Name = "progSit")] public int ProgSit;
        [DataMember(Name = "progStandStart")] public int ProgStandStart;
        [DataMember(Name = "progStandStep")] public int ProgStandStep;
        [DataMember(Name = "progStandMax")] public int ProgStandMax;
        [DataMember(Name = "randSitMin")] public int RandSitMin;
        [DataMember(Name = "randSitMax")] public int RandSitMax;
        [DataMember(Name = "randStandMin")] public int RandStandMin;
        [DataMember(Name = "randStandMax")] public int RandStandMax;
        [DataMember(Name = "startWith")] public string StartWith;      // "sit" | "stand": at startup and after sleep

        // Away (no mouse/keyboard input)
        [DataMember(Name = "pauseWhenAway")] public bool PauseWhenAway;
        [DataMember(Name = "awayMinutes")] public int AwayMinutes;
        [DataMember(Name = "awayRewind")] public bool AwayRewind;       // true: rewind to last input, then pause

        // Breaks (off by default)
        [DataMember(Name = "breaks")] public bool Breaks;
        [DataMember(Name = "breakEvery")] public string BreakEvery;     // "minutes" | "switches"
        [DataMember(Name = "breakMinutes")] public int BreakMinutes;    // of sitting/standing between breaks
        [DataMember(Name = "breakSwitches")] public int BreakSwitches;  // every Nth switch becomes a break
        [DataMember(Name = "breakLength")] public int BreakLength;

        // Mate
        [DataMember(Name = "mate")] public string MateId;

        // Popup
        [DataMember(Name = "screen")] public string ScreenDevice;   // e.g. \\.\DISPLAY2; null/empty = primary
        [DataMember(Name = "anchor")] public string Anchor;
        [DataMember(Name = "customX")] public double CustomX;       // 0..1 across the free space of the work area
        [DataMember(Name = "customY")] public double CustomY;
        [DataMember(Name = "width")] public int PopupWidth;         // logical px (scaled by monitor DPI)
        [DataMember(Name = "popupFont")] public string PopupFont;   // font family of the caption
        [DataMember(Name = "popupTextSize")] public int PopupTextSize; // logical px
        [DataMember(Name = "volume")] public int Volume;            // 0..100
        [DataMember(Name = "repeatSound")] public bool RepeatSound;
        [DataMember(Name = "repeatSeconds")] public int RepeatSeconds; // see RepeatDelay; 0 (older files) = the default
        // Off by default: games are exactly when people forget to move. Stored under a new key (was
        // "waitFullscreen", default on) so the old saved default doesn't carry over; the old key is ignored.
        [DataMember(Name = "holdForFullscreen")] public bool WaitForFullscreen;

        // Desk height sensor (hardware/desk-height), off by default. Heights are in mm, as the desk's display shows them.
        [DataMember(Name = "sensor")] public bool Sensor;
        [DataMember(Name = "sensorPort")] public string SensorPort;            // e.g. "COM8"; null/empty = find it
        [DataMember(Name = "sensorAlways")] public bool SensorAlways;          // false: only while a reminder is up
        [DataMember(Name = "sensorAutoDismiss")] public bool SensorAutoDismiss; // the desk's height confirms reminders
        [DataMember(Name = "sitMinMm")] public int SitMinMm;
        [DataMember(Name = "sitMaxMm")] public int SitMaxMm;
        [DataMember(Name = "standMinMm")] public int StandMinMm;
        [DataMember(Name = "standMaxMm")] public int StandMaxMm;
        [DataMember(Name = "sensorScale")] public double SensorScale;          // height = scale × reading + offset
        [DataMember(Name = "sensorOffsetMm")] public double SensorOffsetMm;
        [DataMember(Name = "sensorCalibrated")] public bool SensorCalibrated;

        // Stats (off by default): how long you sit, stand, take breaks and are away, kept on this PC (see StatsStore).
        [DataMember(Name = "recordStats")] public bool RecordStats;
        [DataMember(Name = "statsKeepMonths")] public int StatsKeepMonths;     // 0 = forever; see StatsKeep

        // Look
        [DataMember(Name = "theme")] public string ThemeId;

        [DataMember(Name = "matesSeeded")] public bool MatesSeeded;          // legacy (1.0–1.1); kept so old files still read
        [DataMember(Name = "seededMates")] public string[] SeededMates;      // bundled mate ids already copied once

        public Settings() => SetDefaults();

        // DataContract deserialization skips constructors; this gives missing fields sane defaults.
        [OnDeserializing]
        private void OnDeserializing(StreamingContext _) => SetDefaults();

        private void SetDefaults()
        {
            Mode = ModeIds.Fixed;
            FixedSit = 45; FixedStand = 15;
            Sequence = "sit 30, stand 10, sit 45, stand 15";
            ClockStandAt = 50; ClockStandFor = 10;
            ProgSit = 45; ProgStandStart = 5; ProgStandStep = 5; ProgStandMax = 20;
            RandSitMin = 30; RandSitMax = 60; RandStandMin = 10; RandStandMax = 20;
            StartWith = "sit";
            PauseWhenAway = true; AwayMinutes = 5; AwayRewind = true;
            Breaks = false; BreakEvery = BreakEveryIds.Minutes; BreakMinutes = 60; BreakSwitches = 2; BreakLength = 5;
            MateId = "default";
            ScreenDevice = null;
            Anchor = "BottomRight";
            CustomX = 1; CustomY = 1;
            PopupWidth = 320;
            PopupFont = PopupText.DefaultFont;
            PopupTextSize = PopupText.DefaultSize;
            Volume = 70;
            RepeatSound = false;
            RepeatSeconds = RepeatDelay.Default;
            WaitForFullscreen = false;
            Sensor = false; SensorPort = null; SensorAlways = false; SensorAutoDismiss = true;
            SitMinMm = 600; SitMaxMm = 900; StandMinMm = 1000; StandMaxMm = 1350;
            SensorScale = 1; SensorOffsetMm = 0; SensorCalibrated = false;
            RecordStats = false; StatsKeepMonths = 0;
            ThemeId = ThemeIds.Sakura;
            MatesSeeded = false;
            SeededMates = null;
        }

        /// <summary>Clamps everything into valid ranges (protects against hand-edited files).</summary>
        public void Normalize()
        {
            FixedSit = Clamp(FixedSit, 1, 600); FixedStand = Clamp(FixedStand, 1, 600);
            ClockStandAt = Clamp(ClockStandAt, 0, 59); ClockStandFor = Clamp(ClockStandFor, 1, 55);
            ProgSit = Clamp(ProgSit, 1, 600);
            ProgStandStart = Clamp(ProgStandStart, 1, 600);
            ProgStandStep = Clamp(ProgStandStep, 0, 120);
            ProgStandMax = Clamp(ProgStandMax, ProgStandStart, 600);
            RandSitMin = Clamp(RandSitMin, 1, 600); RandSitMax = Clamp(RandSitMax, RandSitMin, 600);
            RandStandMin = Clamp(RandStandMin, 1, 600); RandStandMax = Clamp(RandStandMax, RandStandMin, 600);
            if (Sequence == null) Sequence = "";
            if (StartWith != "stand") StartWith = "sit";
            AwayMinutes = Clamp(AwayMinutes, 1, 120);
            if (BreakEvery != BreakEveryIds.Switches) BreakEvery = BreakEveryIds.Minutes;
            BreakMinutes = Clamp(BreakMinutes, 10, 600);
            BreakSwitches = Clamp(BreakSwitches, 1, 20);
            BreakLength = Clamp(BreakLength, 1, 60);
            if (Array.IndexOf(Anchors.Grid, Anchor) < 0 && Anchor != Anchors.Custom) Anchor = "BottomRight";
            CustomX = Math.Max(0, Math.Min(1, CustomX)); CustomY = Math.Max(0, Math.Min(1, CustomY));
            PopupWidth = Clamp(PopupWidth, 120, 900);
            Volume = Clamp(Volume, 0, 100);
            RepeatSeconds = RepeatDelay.Snap(RepeatSeconds);
            if (string.IsNullOrWhiteSpace(PopupFont)) PopupFont = PopupText.DefaultFont;
            PopupTextSize = Clamp(PopupTextSize, PopupText.MinSize, PopupText.MaxSize);
            StatsKeepMonths = StatsKeep.Snap(StatsKeepMonths);
            if (Array.IndexOf(ThemeIds.All, ThemeId) < 0) ThemeId = ThemeIds.Sakura;
            if (string.IsNullOrWhiteSpace(SensorPort)) SensorPort = null;
            // Sitting below standing, the ranges not overlapping.
            SitMinMm = Clamp(SitMinMm, SensorRange.RangeMinMm, SensorRange.RangeMaxMm - 30);
            SitMaxMm = Clamp(SitMaxMm, SitMinMm, SensorRange.RangeMaxMm - 20);
            StandMinMm = Clamp(StandMinMm, SitMaxMm + 10, SensorRange.RangeMaxMm - 10);
            StandMaxMm = Clamp(StandMaxMm, StandMinMm, SensorRange.RangeMaxMm);
            if (double.IsNaN(SensorScale) || SensorScale < DeskCalibration.MinScale || SensorScale > DeskCalibration.MaxScale ||
                double.IsNaN(SensorOffsetMm) || Math.Abs(SensorOffsetMm) > 3000)
            {
                SensorScale = 1; SensorOffsetMm = 0; SensorCalibrated = false;
            }
            if (Mode != ModeIds.Fixed && Mode != ModeIds.Sequence && Mode != ModeIds.Clock &&
                Mode != ModeIds.Progressive && Mode != ModeIds.Random) Mode = ModeIds.Fixed;
            if (Mode == ModeIds.Sequence && !SequenceParser.TryParse(Sequence, out _, out _)) Mode = ModeIds.Fixed;
        }

        public Phase StartPhase => StartWith == "stand" ? Phase.Stand : Phase.Sit;

        private static int Clamp(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;

        public Settings Clone() => (Settings)MemberwiseClone();

        // ---- storage ----

        public static string DataDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StandMate");

        public static string FilePath => Path.Combine(DataDir, "settings.json");

        public static Settings Load()
        {
            var s = Json.TryRead<Settings>(FilePath);
            if (s == null)
            {
                // Unreadable (e.g. a broken hand edit): keep a copy instead of silently overwriting it.
                try { if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".unreadable", true); } catch (Exception) { }
                s = new Settings();
            }
            s.Normalize();
            return s;
        }

        public void Save()
        {
            try { Json.Write(FilePath, this); }
            catch (Exception) { /* settings are best-effort; never crash the tray app over a write */ }
        }
    }
}
