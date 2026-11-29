using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace StandMate.Core
{
    /// <summary>What a stretch of recorded time was spent on.</summary>
    public enum Activity
    {
        Sit,
        Stand,
        Break,
        Away,
    }

    public static class Activities
    {
        /// <summary>
        /// What the Stats record says you're doing, from the app's state; null while paused (nothing is recorded).
        /// With away detection on, no input for the away time is Away, also where the countdown doesn't pause for it
        /// (a reminder waiting for its click, "On the clock"). With it off, idle time is whatever the app's state is.
        /// </summary>
        public static Activity? Of(ScheduleEngine e, TimeSpan idle)
        {
            if (e.State == RunState.Paused) return null;
            if (e.State == RunState.Break) return Activity.Break; // a break runs whether or not you're at the desk
            if (e.PauseWhenAway && idle >= e.AwayThreshold) return Activity.Away;
            if (e.OnBreak) return Activity.Break;                 // "break's over" is up, not clicked yet
            return e.Phase == Phase.Stand ? Activity.Stand : Activity.Sit;
        }
    }

    /// <summary>One stretch of one activity, within one local day.</summary>
    public sealed class StatsSegment
    {
        public DateTime FromUtc, ToUtc;
        public Activity What;

        public TimeSpan Length => ToUtc > FromUtc ? ToUtc - FromUtc : TimeSpan.Zero;
    }

    /// <summary>A day's time per activity.</summary>
    public sealed class DayTotals
    {
        public TimeSpan Sit, Stand, Break, Away;

        public bool Any => Sit + Stand + Break + Away > TimeSpan.Zero;

        /// <summary>Standing out of standing and sitting (breaks and away don't count); null without either.</summary>
        public double? StandingShare
        {
            get
            {
                var both = Sit + Stand;
                return both > TimeSpan.Zero ? Stand.TotalSeconds / both.TotalSeconds : (double?)null;
            }
        }

        public void Add(Activity what, TimeSpan t)
        {
            switch (what)
            {
                case Activity.Sit: Sit += t; break;
                case Activity.Stand: Stand += t; break;
                case Activity.Break: Break += t; break;
                default: Away += t; break;
            }
        }
    }

    /// <summary>How long Stats keeps days ("Keep" on the Stats page).</summary>
    public static class StatsKeep
    {
        /// <summary>The choices, in months; 0 keeps them forever.</summary>
        public static readonly int[] Months = { 0, 12, 3, 1 };

        public static int Snap(int months) => Array.IndexOf(Months, months) >= 0 ? months : 0;

        /// <summary>The first day kept; null when everything is kept.</summary>
        public static DateTime? FirstKept(int months, DateTime today) => months > 0 ? today.Date.AddMonths(-months) : (DateTime?)null;
    }

    /// <summary>
    /// The recorded days: one JSON file per month (by local date) in a folder, each a list of segments. Months are read
    /// when first asked for and written by <see cref="Save"/> when they changed. Without a folder it only keeps them in
    /// memory (screenshots, tests).
    /// </summary>
    public sealed class StatsStore
    {
        private readonly string _dir;
        private readonly Dictionary<string, List<StatsSegment>> _months = new Dictionary<string, List<StatsSegment>>();
        private readonly HashSet<string> _dirty = new HashSet<string>();
        private SortedSet<string> _keys; // months that have a file or segments

        public StatsStore(string dir, TimeZoneInfo zone = null)
        {
            _dir = dir;
            Zone = zone ?? TimeZoneInfo.Local;
        }

        public static string DefaultDir => Path.Combine(Settings.DataDir, "stats");

        /// <summary>The time zone days are counted in (local time; set for tests).</summary>
        public TimeZoneInfo Zone { get; }

        // ---- days ----

        public DateTime LocalDay(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, Zone).Date;

        /// <summary>When a local day starts, in UTC (a day starting in a DST gap starts when the clock resumes).</summary>
        public DateTime DayStartUtc(DateTime localDay)
        {
            var d = DateTime.SpecifyKind(localDay.Date, DateTimeKind.Unspecified);
            for (int i = 0; i < 4 && Zone.IsInvalidTime(d); i++) d = d.AddMinutes(30);
            return TimeZoneInfo.ConvertTimeToUtc(d, Zone);
        }

        public DateTime NextDayStartUtc(DateTime utc) => DayStartUtc(LocalDay(utc).AddDays(1));

        private static string Key(DateTime localDay) => localDay.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        private string KeyOf(StatsSegment s) => Key(LocalDay(s.FromUtc));

        // ---- reading ----

        /// <summary>The segments of a local day, in order.</summary>
        public List<StatsSegment> Day(DateTime localDay)
        {
            localDay = localDay.Date;
            var list = Month(Key(localDay), false);
            if (list == null) return new List<StatsSegment>();
            return list.Where(s => LocalDay(s.FromUtc) == localDay && s.Length > TimeSpan.Zero).OrderBy(s => s.FromUtc).ToList();
        }

        public DayTotals Totals(DateTime localDay)
        {
            var t = new DayTotals();
            foreach (var s in Day(localDay)) t.Add(s.What, s.Length);
            return t;
        }

        public bool HasData => Keys.Any(k => Month(k, false)?.Count > 0);

        /// <summary>The first day with anything recorded; null when nothing is.</summary>
        public DateTime? FirstDay
        {
            get
            {
                foreach (var k in Keys)
                {
                    var list = Month(k, false);
                    if (list != null && list.Count > 0) return list.Min(s => LocalDay(s.FromUtc));
                }
                return null;
            }
        }

        private SortedSet<string> Keys
        {
            get
            {
                if (_keys != null) return _keys;
                _keys = new SortedSet<string>(StringComparer.Ordinal);
                if (_dir != null && Directory.Exists(_dir))
                    foreach (var f in Directory.GetFiles(_dir, "????-??.json"))
                        _keys.Add(Path.GetFileNameWithoutExtension(f));
                return _keys;
            }
        }

        private List<StatsSegment> Month(string key, bool create)
        {
            if (_months.TryGetValue(key, out var list)) return list;
            if (Keys.Contains(key) && _dir != null)
            {
                list = Load(key);
                _months[key] = list;
                return list;
            }
            if (!create) return null;
            list = new List<StatsSegment>();
            _months[key] = list;
            Keys.Add(key);
            return list;
        }

        private string PathOf(string key) => Path.Combine(_dir, key + ".json");

        private List<StatsSegment> Load(string key)
        {
            string path = PathOf(key);
            var file = Json.TryRead<MonthFile>(path);
            if (file == null)
            {
                // Unreadable (e.g. a broken hand edit): keep a copy before it's ever written over.
                try { if (File.Exists(path)) File.Copy(path, path + ".unreadable", true); } catch (Exception) { }
                return new List<StatsSegment>();
            }
            var list = new List<StatsSegment>();
            foreach (var s in file.Segments ?? new List<SegmentData>())
            {
                if (s == null || !Enum.TryParse(s.What, true, out Activity what) || !Enum.IsDefined(typeof(Activity), what) || s.To <= s.From) continue;
                list.Add(new StatsSegment { FromUtc = FromUnix(s.From), ToUtc = FromUnix(s.To), What = what });
            }
            return list;
        }

        // ---- writing ----

        public void Add(StatsSegment s)
        {
            string key = KeyOf(s);
            Month(key, true).Add(s);
            _dirty.Add(key);
        }

        public void Remove(StatsSegment s)
        {
            string key = KeyOf(s);
            if (Month(key, false)?.Remove(s) == true) _dirty.Add(key);
        }

        /// <summary>A segment that was added has changed (it got longer or shorter).</summary>
        public void Touched(StatsSegment s) => _dirty.Add(KeyOf(s));

        /// <summary>Writes the months that changed. Never throws: Stats are best-effort, like the settings.</summary>
        public void Save()
        {
            if (_dir == null) { _dirty.Clear(); return; }
            foreach (var key in _dirty.ToList())
            {
                try
                {
                    var list = Month(key, false);
                    if (list == null || list.Count == 0)
                    {
                        if (File.Exists(PathOf(key))) File.Delete(PathOf(key));
                        _months.Remove(key);
                        Keys.Remove(key);
                    }
                    else
                    {
                        var file = new MonthFile
                        {
                            Segments = list.OrderBy(s => s.FromUtc).Where(s => s.Length > TimeSpan.Zero).Select(s => new SegmentData
                            {
                                From = ToUnix(s.FromUtc), To = ToUnix(s.ToUtc), What = s.What.ToString().ToLowerInvariant(),
                            }).ToList(),
                        };
                        Json.Write(PathOf(key), file);
                    }
                    _dirty.Remove(key);
                }
                catch (Exception) { }
            }
        }

        /// <summary>How many months are in memory (for tests).</summary>
        public int LoadedMonths => _months.Count;

        /// <summary>
        /// Lets go of the months in memory that are saved, except <paramref name="keepKeyOf"/>'s (the one being recorded
        /// into). They're read again from their files when asked for.
        /// </summary>
        public void Unload(StatsSegment keepKeyOf)
        {
            string keep = keepKeyOf == null ? null : KeyOf(keepKeyOf);
            foreach (var key in _months.Keys.ToList())
                if (key != keep && !_dirty.Contains(key)) _months.Remove(key);
        }

        /// <summary>Whether anything recorded is from before <paramref name="localDay"/>.</summary>
        public bool HasBefore(DateTime localDay) =>
            Keys.Any(k => string.CompareOrdinal(k, Key(localDay)) <= 0 && Month(k, false)?.Any(s => LocalDay(s.FromUtc) < localDay.Date) == true);

        /// <summary>Deletes every day before <paramref name="localDay"/>, and saves.</summary>
        public void DeleteBefore(DateTime localDay)
        {
            foreach (var k in Keys.Where(k => string.CompareOrdinal(k, Key(localDay)) <= 0).ToList())
            {
                var list = Month(k, false);
                if (list == null) continue;
                if (list.RemoveAll(s => LocalDay(s.FromUtc) < localDay.Date) > 0) _dirty.Add(k);
            }
            Save();
        }

        /// <summary>Deletes everything recorded.</summary>
        public void DeleteAll()
        {
            foreach (var k in Keys.ToList())
            {
                _months[k] = new List<StatsSegment>();
                _dirty.Add(k);
            }
            Save();
        }

        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static long ToUnix(DateTime utc) => (long)Math.Round((utc - Epoch).TotalSeconds);
        private static DateTime FromUnix(long s) => Epoch.AddSeconds(s);

        [DataContract]
        internal sealed class MonthFile
        {
            [DataMember(Name = "segments")] public List<SegmentData> Segments;
        }

        /// <summary>A segment on disk: UTC seconds since 1970, and sit, stand, break or away.</summary>
        [DataContract]
        internal sealed class SegmentData
        {
            [DataMember(Name = "from")] public long From;
            [DataMember(Name = "to")] public long To;
            [DataMember(Name = "what")] public string What;
        }
    }

    /// <summary>
    /// Turns what the app is doing, sampled every so often, into segments in a <see cref="StatsStore"/>. The current
    /// segment grows to the latest sample; a longer pause between samples (the PC asleep, StandMate not running) ends
    /// it there, so that time stays empty. Segments end at local midnight, so each belongs to one day.
    /// </summary>
    public sealed class StatsRecorder
    {
        /// <summary>Samples further apart than this mean nothing was running in between.</summary>
        public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(2);

        private StatsSegment _open;

        public StatsRecorder(StatsStore store) => Store = store;

        public StatsStore Store { get; }

        /// <summary>Something recorded changed (a sample, a deletion).</summary>
        public event Action Changed;

        /// <summary>
        /// Records what's happening at <paramref name="nowUtc"/>; null records nothing (paused). Returns true when a
        /// segment started or ended (worth saving right away).
        /// </summary>
        /// <param name="idle">Time since the last input. Away starts back then, and coming back from away when the input came.</param>
        /// <param name="awayAfter">How long after the last input away starts: 0 (rewind to the last input) or the away time.</param>
        public bool Observe(DateTime nowUtc, Activity? what, TimeSpan idle, TimeSpan awayAfter)
        {
            bool changed = false;
            if (_open != null && (nowUtc - _open.ToUtc > MaxGap || nowUtc < _open.ToUtc))
            {
                _open = null; // asleep or not running since the last sample (or the clock went back)
                changed = true;
            }
            if (_open != null) changed |= SplitAtMidnight(nowUtc);

            if (what == null)
            {
                if (_open != null) { Extend(nowUtc); _open = null; changed = true; }
            }
            else if (_open == null)
            {
                Open(what.Value, nowUtc);
                changed = true;
            }
            else if (_open.What == what)
            {
                Extend(nowUtc);
            }
            else
            {
                var at = nowUtc;
                if (what == Activity.Away) at = nowUtc - idle + awayAfter;
                else if (_open.What == Activity.Away) at = nowUtc - idle;
                if (at > nowUtc) at = nowUtc;
                if (at < _open.FromUtc) at = _open.FromUtc;
                _open.ToUtc = at;
                if (_open.Length <= TimeSpan.Zero) Store.Remove(_open);
                else Store.Touched(_open);
                Open(what.Value, at);
                _open.ToUtc = nowUtc;
                changed = true;
            }
            Changed?.Invoke();
            return changed;
        }

        /// <summary>
        /// Writes what changed, then keeps only the month being recorded into in memory, so memory doesn't grow with
        /// time or with the months looked at on the Stats page.
        /// </summary>
        public void Save()
        {
            Store.Save();
            Store.Unload(_open);
        }

        /// <summary>Recording was turned off (or StandMate is closing): the current segment ends now.</summary>
        public void Stop(DateTime nowUtc)
        {
            if (_open == null) return;
            if (nowUtc - _open.ToUtc <= MaxGap && nowUtc >= _open.ToUtc)
            {
                SplitAtMidnight(nowUtc);
                Extend(nowUtc);
            }
            _open = null;
            Changed?.Invoke();
        }

        /// <summary>Deletes everything recorded; recording (if on) starts over with the next sample.</summary>
        public void DeleteAll()
        {
            _open = null;
            Store.DeleteAll();
            Changed?.Invoke();
        }

        /// <summary>Deletes the days before <paramref name="localDay"/>.</summary>
        public void DeleteBefore(DateTime localDay)
        {
            if (_open != null && Store.LocalDay(_open.FromUtc) < localDay.Date) _open = null;
            Store.DeleteBefore(localDay);
            Changed?.Invoke();
        }

        private void Open(Activity what, DateTime fromUtc)
        {
            _open = new StatsSegment { FromUtc = fromUtc, ToUtc = fromUtc, What = what };
            Store.Add(_open);
        }

        private void Extend(DateTime nowUtc)
        {
            _open.ToUtc = nowUtc;
            Store.Touched(_open);
        }

        /// <summary>The current segment crossed midnight: it ends there and goes on in a new one.</summary>
        private bool SplitAtMidnight(DateTime nowUtc)
        {
            bool split = false;
            for (var midnight = Store.NextDayStartUtc(_open.FromUtc); midnight <= nowUtc; midnight = Store.NextDayStartUtc(midnight))
            {
                _open.ToUtc = midnight;
                Store.Touched(_open);
                Open(_open.What, midnight);
                split = true;
            }
            return split;
        }
    }
}
