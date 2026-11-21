using System;
using StandMate.Core;
using Xunit;

namespace StandMate.Tests
{
    public class SensorTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 11, 21, 12, 0, 0, DateTimeKind.Utc);

        [Theory]
        [InlineData("1043", true, 1043)]
        [InlineData(" 712\r", true, 712)]
        [InlineData("# sensor ready", false, 0)]
        [InlineData("0", false, 0)]
        [InlineData("-5", false, 0)]
        [InlineData("99999", false, 0)]
        [InlineData("12ab", false, 0)]
        [InlineData("", false, 0)]
        public void ParsesSensorLines(string line, bool ok, int mm)
        {
            Assert.Equal(ok, SensorLine.TryParse(line, out int got));
            if (ok) Assert.Equal(mm, got);
        }

        [Fact]
        public void StatusLinesAreRecognised()
        {
            Assert.True(SensorLine.IsStatus("# sensor not found (check wiring)"));
            Assert.False(SensorLine.IsStatus("1043"));
        }

        [Fact]
        public void OnePointCalibrationShiftsTheReading()
        {
            var c = DeskCalibration.OnePoint(700, 725);
            Assert.Equal(725, c.ToHeight(700), 6);
            Assert.Equal(1225, c.ToHeight(1200), 6);
        }

        [Fact]
        public void TwoPointCalibrationFitsBothHeights()
        {
            Assert.True(DeskCalibration.TryTwoPoint(700, 725, 1200, 1235, out var c, out _));
            Assert.Equal(725, c.ToHeight(700), 6);
            Assert.Equal(1235, c.ToHeight(1200), 6);
        }

        [Fact]
        public void TwoPointCalibrationRejectsHeightsTooClose()
        {
            Assert.False(DeskCalibration.TryTwoPoint(700, 725, 750, 775, out _, out string error));
            Assert.NotNull(error);
        }

        [Fact]
        public void TwoPointCalibrationRejectsNonsense()
        {
            // The desk moved 50 cm by the sensor, but the numbers entered say 10 cm.
            Assert.False(DeskCalibration.TryTwoPoint(700, 725, 1200, 825, out _, out string error));
            Assert.NotNull(error);
        }

        [Fact]
        public void PositionNeedsToStayInARangeBeforeItCounts()
        {
            var s = new Settings();
            var t = new DeskPositionTracker { Hold = TimeSpan.FromSeconds(1.5) };
            Assert.False(t.Add(720, T0, s));
            Assert.False(t.Add(720, T0.AddSeconds(1), s));
            Assert.Null(t.Stable);
            Assert.True(t.Add(721, T0.AddSeconds(1.6), s));
            Assert.Equal(Phase.Sit, t.Stable);
        }

        [Fact]
        public void PassingThroughARangeDoesNotCount()
        {
            var s = new Settings(); // stand from 100 cm
            var t = new DeskPositionTracker { Hold = TimeSpan.FromSeconds(1.5) };
            t.Add(720, T0, s);
            t.Add(720, T0.AddSeconds(2), s);
            Assert.Equal(Phase.Sit, t.Stable);

            // Rising: between the ranges, then briefly at a standing height, then back down.
            t.Add(950, T0.AddSeconds(3), s);
            t.Add(1050, T0.AddSeconds(4), s);
            t.Add(800, T0.AddSeconds(5), s);
            t.Add(800, T0.AddSeconds(5.5), s);
            Assert.Equal(Phase.Sit, t.Stable);

            Assert.False(t.Add(1100, T0.AddSeconds(6), s));
            Assert.True(t.Add(1100, T0.AddSeconds(7.6), s));
            Assert.Equal(Phase.Stand, t.Stable);
        }

        [Fact]
        public void BetweenTheRangesForLongIsNeither()
        {
            var s = new Settings();
            var t = new DeskPositionTracker { Hold = TimeSpan.FromSeconds(1.5) };
            t.Add(720, T0, s);
            t.Add(720, T0.AddSeconds(2), s);
            t.Add(950, T0.AddSeconds(3), s);
            Assert.True(t.Add(950, T0.AddSeconds(5), s));
            Assert.Null(t.Stable);
        }

        [Fact]
        public void ResetForgetsThePosition()
        {
            var s = new Settings();
            var t = new DeskPositionTracker();
            t.Add(720, T0, s);
            t.Add(720, T0.AddSeconds(2), s);
            t.Reset();
            Assert.Null(t.Stable);
            t.Add(720, T0.AddSeconds(3), s);
            Assert.True(t.Add(720, T0.AddSeconds(5), s)); // reported again
        }

        [Fact]
        public void RangesAreKeptApartAndInOrder()
        {
            var s = new Settings { SitMinMm = 700, SitMaxMm = 1100, StandMinMm = 1000, StandMaxMm = 900 };
            s.Normalize();
            Assert.True(s.SitMinMm <= s.SitMaxMm);
            Assert.True(s.SitMaxMm < s.StandMinMm);
            Assert.True(s.StandMinMm <= s.StandMaxMm);
        }

        [Fact]
        public void BrokenCalibrationIsReset()
        {
            var s = new Settings { SensorScale = 5, SensorOffsetMm = 10, SensorCalibrated = true };
            s.Normalize();
            Assert.Equal(1, s.SensorScale);
            Assert.Equal(0, s.SensorOffsetMm);
            Assert.False(s.SensorCalibrated);
        }

        [Fact]
        public void SensorIsOffByDefault()
        {
            var s = new Settings();
            Assert.False(s.Sensor);
            Assert.False(s.SensorAlways);
            Assert.True(s.SensorAutoDismiss);
        }

        [Fact]
        public void SmootherIgnoresSmallJitter()
        {
            var sm = new DeskSmoother { Window = 5, DeadbandMm = 4 };
            sm.Add(700);
            foreach (var mm in new[] { 702, 699, 701, 703, 698, 700, 702, 701 })
                Assert.Equal(700, sm.Add(mm));
        }

        [Fact]
        public void SmootherIgnoresASingleSpike()
        {
            var sm = new DeskSmoother { Window = 5, DeadbandMm = 4 };
            foreach (var mm in new[] { 700, 700, 701, 700 }) sm.Add(mm);
            Assert.Equal(700, sm.Add(760));
            Assert.Equal(700, sm.Add(700));
        }

        [Fact]
        public void SmootherFollowsRealMovement()
        {
            var sm = new DeskSmoother { Window = 5, DeadbandMm = 4 };
            foreach (var mm in new[] { 700, 700, 700, 700, 700 }) sm.Add(mm);
            double last = 0;
            foreach (var mm in new[] { 730, 760, 790, 820, 850, 850, 850 }) last = sm.Add(mm);
            Assert.Equal(850, last);
        }

        [Fact]
        public void SteadyMeansTheLastReadingsAgree()
        {
            Assert.True(DeskFormat.IsSteady(new[] { 900, 1000, 1001, 1002, 1000, 999, 1003, 1001, 1000 }));
            Assert.False(DeskFormat.IsSteady(new[] { 1000, 1010, 1020, 1030, 1040, 1050, 1060, 1070 }));
            Assert.False(DeskFormat.IsSteady(new[] { 1000, 1000 }));
        }
    }
}
