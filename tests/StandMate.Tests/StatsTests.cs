using System;
using System.IO;
using System.Linq;
using StandMate.Core;
using Xunit;

namespace StandMate.Tests
{
    public class StatsTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 11, 9, 9, 0, 0, DateTimeKind.Utc);
        private static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

        private static StatsRecorder NewRecorder(string dir = null) => new StatsRecorder(new StatsStore(dir, TimeZoneInfo.Utc));

        /// <summary>Samples every 30 s from <paramref name="from"/> for <paramref name="minutes"/>, with no idle time.</summary>
        private static DateTime Run(StatsRecorder r, DateTime from, double minutes, Activity? what)
        {
            var t = from;
            var end = from.AddMinutes(minutes);
            for (; t <= end; t = t.AddSeconds(30)) r.Observe(t, what, TimeSpan.Zero, TimeSpan.Zero);
            return end;
        }

        private static ScheduleEngine Engine(bool pauseWhenAway = true)
        {
            var e = new ScheduleEngine(new FixedMode(45, 15)) { AwayThreshold = Min(5), PauseWhenAway = pauseWhenAway };
            e.Start(Phase.Sit, T0);
            return e;
        }

        // ---------------- what's recorded ----------------

        [Fact]
        public void Records_the_phase_and_nothing_while_paused()
        {
            var e = Engine();
            Assert.Equal(Activity.Sit, Activities.Of(e, Min(0)));
            e.SwitchTo(Phase.Stand, T0.AddMinutes(1));
            Assert.Equal(Activity.Stand, Activities.Of(e, Min(0)));
            e.Pause(T0.AddMinutes(2), null);
            Assert.Null(Activities.Of(e, Min(0)));
            Assert.Null(Activities.Of(e, Min(30)));
        }

        [Fact]
        public void A_waiting_reminder_still_counts_as_the_current_phase()
        {
            var e = Engine();
            e.Update(T0.AddMinutes(45), Min(0), 1, false);
            Assert.Equal(RunState.Due, e.State);
            Assert.Equal(Activity.Sit, Activities.Of(e, Min(1)));
        }

        [Fact]
        public void Idle_is_away_only_with_away_detection_on()
        {
            var on = Engine(pauseWhenAway: true);
            Assert.Equal(Activity.Sit, Activities.Of(on, Min(4)));
            Assert.Equal(Activity.Away, Activities.Of(on, Min(5)));

            // Off: you may be at the desk without touching the mouse, so it's whatever the app's state is.
            var off = Engine(pauseWhenAway: false);
            Assert.Equal(Activity.Sit, Activities.Of(off, Min(90)));
        }

        [Fact]
        public void A_reminder_left_waiting_while_idle_is_away()
        {
            var e = Engine();
            e.Update(T0.AddMinutes(45), Min(0), 1, false);
            Assert.Equal(Activity.Away, Activities.Of(e, Min(60)));
        }

        [Fact]
        public void Breaks_count_as_breaks_and_an_unclicked_end_while_idle_as_away()
        {
            var e = Engine();
            e.SetBreaks(new BreakRule(BreakTrigger.Minutes, 60, 2, 5), T0);
            Assert.True(e.TakeBreak(T0.AddMinutes(10)));
            Assert.Equal(Activity.Break, Activities.Of(e, Min(30))); // idle on a break is the break
            e.Update(T0.AddMinutes(15), Min(5), 1, false);           // "break's over" is up
            Assert.Equal(Activity.Break, Activities.Of(e, Min(1)));
            Assert.Equal(Activity.Away, Activities.Of(e, Min(6)));
        }

        // ---------------- recording ----------------

        [Fact]
        public void Totals_add_up_per_activity()
        {
            var r = NewRecorder();
            var t = Run(r, T0, 45, Activity.Sit);
            t = Run(r, t, 15, Activity.Stand);
            Run(r, t, 5, Activity.Break);

            var day = r.Store.Totals(T0.Date);
            Assert.Equal(Min(45), day.Sit);
            Assert.Equal(Min(15), day.Stand);
            Assert.Equal(Min(5), day.Break);
            Assert.Equal(0.25, day.StandingShare.Value, 3); // breaks and away don't count
        }

        /// <summary>
        /// No input from <paramref name="lastInput"/> on, sampled every 30 s until <paramref name="until"/>, the way the
        /// app does it: sitting until the away time (5 min) has passed, away after.
        /// </summary>
        private static void Idle(StatsRecorder r, DateTime lastInput, DateTime until, TimeSpan awayAfter)
        {
            for (var t = lastInput.AddSeconds(30); t <= until; t = t.AddSeconds(30))
            {
                var idle = t - lastInput;
                r.Observe(t, idle >= Min(5) ? Activity.Away : Activity.Sit, idle, awayAfter);
            }
        }

        [Fact]
        public void Away_starts_at_the_last_input_and_ends_when_input_comes_back()
        {
            var r = NewRecorder();
            var t = Run(r, T0, 20, Activity.Sit);           // last input at t
            Idle(r, t, t.AddMinutes(16), TimeSpan.Zero);     // rewind: away from the last input
            // Back: input 20 s ago, noticed now.
            var back = t.AddMinutes(16).AddSeconds(30);
            r.Observe(back, Activity.Sit, TimeSpan.FromSeconds(20), TimeSpan.Zero);

            var segs = r.Store.Day(T0.Date);
            Assert.Equal(new[] { Activity.Sit, Activity.Away, Activity.Sit }, segs.Select(s => s.What));
            Assert.Equal(t, segs[0].ToUtc);
            Assert.Equal(back.AddSeconds(-20), segs[1].ToUtc);
            Assert.Equal(Min(20) + TimeSpan.FromSeconds(20), r.Store.Totals(T0.Date).Sit); // incl. the 20 s since coming back
        }

        [Fact]
        public void Without_rewind_away_starts_when_the_away_time_ran_out()
        {
            var r = NewRecorder();
            var t = Run(r, T0, 20, Activity.Sit);
            Idle(r, t, t.AddMinutes(10), awayAfter: Min(5));
            var segs = r.Store.Day(T0.Date);
            Assert.Equal(new[] { Activity.Sit, Activity.Away }, segs.Select(s => s.What));
            Assert.Equal(t.AddMinutes(5), segs[0].ToUtc);
        }

        [Fact]
        public void Pausing_leaves_a_gap()
        {
            var r = NewRecorder();
            var t = Run(r, T0, 10, Activity.Sit);
            t = Run(r, t, 30, null);
            Run(r, t, 10, Activity.Sit);

            var segs = r.Store.Day(T0.Date);
            Assert.Equal(2, segs.Count);
            Assert.Equal(Min(20), r.Store.Totals(T0.Date).Sit);
        }

        [Fact]
        public void Sleep_or_a_closed_app_leaves_a_gap()
        {
            var r = NewRecorder();
            var t = Run(r, T0, 10, Activity.Sit);
            // No samples for an hour (asleep), then the old state is sampled once more before the wake is handled.
            Run(r, t.AddHours(1), 10, Activity.Sit);
            Assert.Equal(Min(20), r.Store.Totals(T0.Date).Sit);
            Assert.Equal(2, r.Store.Day(T0.Date).Count);
        }

        [Fact]
        public void Segments_end_at_midnight()
        {
            var r = NewRecorder();
            var late = new DateTime(2026, 11, 9, 23, 50, 0, DateTimeKind.Utc);
            Run(r, late, 20, Activity.Stand);
            Assert.Equal(Min(10), r.Store.Totals(late.Date).Stand);
            Assert.Equal(Min(10), r.Store.Totals(late.Date.AddDays(1)).Stand);
        }

        [Fact]
        public void Stopping_ends_the_segment_and_keeps_it()
        {
            var r = NewRecorder();
            var t = Run(r, T0, 10, Activity.Sit);
            r.Stop(t.AddSeconds(20));
            Run(r, t.AddMinutes(1), 1, Activity.Sit); // starts a new one, the minute in between stays empty
            Assert.Equal(2, r.Store.Day(T0.Date).Count);
            Assert.Equal(Min(10) + TimeSpan.FromSeconds(20) + Min(1), r.Store.Totals(T0.Date).Sit);
        }

        // ---------------- keeping ----------------

        [Fact]
        public void Keep_deletes_older_days_only()
        {
            var r = NewRecorder();
            Run(r, T0.AddDays(-40), 10, Activity.Sit);
            Run(r, T0, 10, Activity.Stand);
            var first = StatsKeep.FirstKept(1, T0.Date).Value;
            Assert.True(r.Store.HasBefore(first));
            r.DeleteBefore(first);
            Assert.False(r.Store.HasBefore(first));
            Assert.False(r.Store.Totals(T0.AddDays(-40).Date).Any);
            Assert.Equal(Min(10), r.Store.Totals(T0.Date).Stand);
            Assert.Null(StatsKeep.FirstKept(0, T0.Date)); // forever
        }

        [Fact]
        public void Saving_keeps_only_the_month_being_recorded_in_memory()
        {
            string dir = Path.Combine(Path.GetTempPath(), "standmate-stats-" + Guid.NewGuid().ToString("N"));
            try
            {
                var r = NewRecorder(dir);
                Run(r, T0.AddMonths(-2), 30, Activity.Sit);
                Run(r, T0.AddMonths(-1), 30, Activity.Stand);
                var t = Run(r, T0, 10, Activity.Sit);
                r.Save();
                Assert.Equal(1, r.Store.LoadedMonths);

                // Recording goes on into the month kept in memory, and earlier months read back from their files.
                t = Run(r, t, 10, Activity.Sit);
                Assert.Equal(Min(30), r.Store.Totals(T0.AddMonths(-1).Date).Stand); // looked at: read again
                Assert.Equal(2, r.Store.LoadedMonths);
                r.Save();
                Assert.Equal(1, r.Store.LoadedMonths);

                var again = new StatsStore(dir, TimeZoneInfo.Utc);
                Assert.Equal(Min(20), again.Totals(T0.Date).Sit);
                Assert.Equal(Min(30), again.Totals(T0.AddMonths(-2).Date).Sit);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        [Fact]
        public void Saves_one_file_per_month_and_reads_it_back()
        {
            string dir = Path.Combine(Path.GetTempPath(), "standmate-stats-" + Guid.NewGuid().ToString("N"));
            try
            {
                var r = NewRecorder(dir);
                Run(r, T0.AddMonths(-1), 30, Activity.Sit);
                var t = Run(r, T0, 20, Activity.Sit);
                Run(r, t, 10, Activity.Stand);
                r.Store.Save();
                Assert.True(File.Exists(Path.Combine(dir, "2026-10.json")));
                Assert.True(File.Exists(Path.Combine(dir, "2026-11.json")));

                var again = new StatsStore(dir, TimeZoneInfo.Utc);
                Assert.Equal(Min(20), again.Totals(T0.Date).Sit);
                Assert.Equal(Min(10), again.Totals(T0.Date).Stand);
                Assert.Equal(T0.AddMonths(-1).Date, again.FirstDay);

                new StatsRecorder(again).DeleteAll();
                Assert.False(new StatsStore(dir, TimeZoneInfo.Utc).HasData);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
