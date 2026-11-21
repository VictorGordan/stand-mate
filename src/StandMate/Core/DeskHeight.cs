using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace StandMate.Core
{
    /// <summary>
    /// One line from the desk height sensor (hardware/desk-height): a distance in millimetres, e.g. "1043".
    /// Lines starting with '#' are the sensor's status messages.
    /// </summary>
    public static class SensorLine
    {
        public const int MaxMm = 8000;

        public static bool TryParse(string line, out int mm)
        {
            mm = 0;
            if (string.IsNullOrWhiteSpace(line)) return false;
            line = line.Trim();
            return int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out mm) && mm > 0 && mm <= MaxMm;
        }

        public static bool IsStatus(string line) => line != null && line.TrimStart().StartsWith("#", StringComparison.Ordinal);
    }

    /// <summary>Turns the sensor's distance into the height the desk's own display shows: height = Scale × raw + Offset.</summary>
    public struct DeskCalibration
    {
        public const double MinScale = 0.8, MaxScale = 1.25;
        /// <summary>The two calibration heights must be at least this far apart (mm of sensor reading).</summary>
        public const double MinSpanMm = 100;

        public double Scale;
        public double OffsetMm;

        public DeskCalibration(double scale, double offsetMm)
        {
            Scale = scale;
            OffsetMm = offsetMm;
        }

        public static DeskCalibration Identity => new DeskCalibration(1, 0);

        public static DeskCalibration From(Settings s) => new DeskCalibration(s.SensorScale, s.SensorOffsetMm);

        public double ToHeight(double rawMm) => Scale * rawMm + OffsetMm;

        /// <summary>One known height: keeps the scale, shifts the offset so <paramref name="rawMm"/> reads <paramref name="heightMm"/>.</summary>
        public static DeskCalibration OnePoint(double rawMm, double heightMm, double scale = 1) =>
            new DeskCalibration(scale, heightMm - scale * rawMm);

        /// <summary>Two known heights: scale and offset. False (with a message for the user) when they don't make sense.</summary>
        public static bool TryTwoPoint(double raw1, double height1, double raw2, double height2,
                                       out DeskCalibration result, out string error)
        {
            result = Identity;
            if (Math.Abs(raw2 - raw1) < MinSpanMm)
            {
                error = "The two heights are too close together. Move the desk at least 10 cm further and try again.";
                return false;
            }
            double scale = (height2 - height1) / (raw2 - raw1);
            if (scale < MinScale || scale > MaxScale)
            {
                error = "Those two heights don't match how far the sensor saw the desk move. Check the numbers you " +
                        "entered and try again.";
                return false;
            }
            result = new DeskCalibration(scale, height1 - scale * raw1);
            error = null;
            return true;
        }
    }

    /// <summary>
    /// Steadies the sensor's readings for display and for deciding sit/stand: the median of the last few readings,
    /// and a dead band so changes of a millimetre or two don't make the number flicker. Real movement (more than
    /// the dead band) comes through straight away.
    /// </summary>
    public sealed class DeskSmoother
    {
        private readonly List<int> _recent = new List<int>();

        public int Window { get; set; } = 5;
        public int DeadbandMm { get; set; } = 4;

        /// <summary>The steadied distance in mm, or null before the first reading.</summary>
        public double? Value { get; private set; }

        public double Add(int rawMm)
        {
            _recent.Add(rawMm);
            while (_recent.Count > Window) _recent.RemoveAt(0);
            double median = DeskFormat.Median(_recent);
            if (!Value.HasValue || Math.Abs(median - Value.Value) >= DeadbandMm) Value = median;
            return Value.Value;
        }

        public void Reset()
        {
            _recent.Clear();
            Value = null;
        }
    }

    /// <summary>Whether the desk is at a sitting or a standing height, once it has stayed there for a moment.</summary>
    public sealed class DeskPositionTracker
    {
        /// <summary>How long a height has to stay in a range to count (the desk has stopped, not just passing through).</summary>
        public TimeSpan Hold { get; set; } = TimeSpan.FromSeconds(1.5);

        /// <summary>Sit or Stand; null while unknown or between the two ranges.</summary>
        public Phase? Stable { get; private set; }

        private bool _any;
        private Phase? _candidate;
        private DateTime _since;

        /// <summary>Adds a reading. True when <see cref="Stable"/> changed.</summary>
        public bool Add(double heightMm, DateTime nowUtc, Settings s)
        {
            var c = Classify(heightMm, s);
            if (!_any || c != _candidate)
            {
                _any = true;
                _candidate = c;
                _since = nowUtc;
            }
            if (c == Stable || nowUtc - _since < Hold) return false;
            Stable = c;
            return true;
        }

        public void Reset()
        {
            _any = false;
            _candidate = null;
            Stable = null;
        }

        public static Phase? Classify(double heightMm, Settings s)
        {
            if (heightMm >= s.SitMinMm && heightMm <= s.SitMaxMm) return Phase.Sit;
            if (heightMm >= s.StandMinMm && heightMm <= s.StandMaxMm) return Phase.Stand;
            return null;
        }
    }

    public static class DeskFormat
    {
        /// <summary>"72.4 cm" (with the user's decimal separator).</summary>
        public static string Cm(double mm) => (mm / 10).ToString("0.0", CultureInfo.CurrentCulture) + " cm";

        /// <summary>True when the last <paramref name="count"/> readings are within <paramref name="toleranceMm"/> of each other.</summary>
        public static bool IsSteady(IReadOnlyList<int> recent, int count = 6, int toleranceMm = 10)
        {
            if (recent == null || recent.Count < count) return false;
            var last = recent.Skip(recent.Count - count).ToList();
            return last.Max() - last.Min() <= toleranceMm;
        }

        public static double Median(IEnumerable<int> values)
        {
            var v = values.OrderBy(x => x).ToList();
            if (v.Count == 0) return 0;
            return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2.0;
        }
    }
}
