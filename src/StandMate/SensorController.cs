using System;
using System.Collections.Generic;
using StandMate.Core;
using StandMate.Platform;

namespace StandMate
{
    /// <summary>
    /// The desk height sensor as the app sees it: whether it's connected, the current height (calibrated), and
    /// whether that's a sitting or a standing height. The serial port is only open while someone needs it: the app
    /// (always, or while a reminder is up, per the settings), the Sensor settings page, or the calibration window.
    /// Everything here runs on the UI thread.
    /// </summary>
    internal sealed class SensorController : IDisposable
    {
        private const int RecentCount = 12;

        private readonly Settings _settings;
        private readonly DeskSensor _reader;
        private readonly DeskPositionTracker _tracker = new DeskPositionTracker();
        private readonly List<int> _recent = new List<int>();
        private readonly DeskSmoother _smoother = new DeskSmoother();
        private bool _appWants;
        private int _watchers;

        /// <summary>Anything changed: a reading, the connection, the position. For live displays.</summary>
        public event Action Changed;

        /// <summary>The desk has settled at a sitting or standing height.</summary>
        public event Action<Phase> PositionChanged;

        public SensorController(Action<Action> post, Settings settings)
        {
            _settings = settings;
            _reader = new DeskSensor(post);
            _reader.Reading += OnReading;
            _reader.StateChanged += (state, port) =>
            {
                State = state;
                Port = port;
                if (state != SensorState.Reading) ClearReadings();
                Changed?.Invoke();
            };
        }

        public SensorState State { get; private set; } = SensorState.Off;
        public string Port { get; private set; }

        /// <summary>The sensor's distance in mm, steadied (see <see cref="DeskSmoother"/>), or null.</summary>
        public double? Raw => _smoother.Value;

        /// <summary>The recent readings as the board sent them, oldest first (about 2 s worth).</summary>
        public IReadOnlyList<int> Recent => _recent;

        /// <summary>The desk height as its display would show it, in mm, or null.</summary>
        public double? Height => Raw.HasValue ? DeskCalibration.From(_settings).ToHeight(Raw.Value) : (double?)null;

        /// <summary>The readings have stopped changing (the desk isn't moving).</summary>
        public bool Steady => DeskFormat.IsSteady(_recent);

        /// <summary>Sit/Stand once the desk has settled in one of the ranges; null otherwise.</summary>
        public Phase? Position => _tracker.Stable;

        /// <summary>While calibrating, the app doesn't act on the desk's position (the heights are changing).</summary>
        public bool Calibrating { get; set; }

        /// <summary>The app wants readings (sensor on, and "always" or a reminder is up).</summary>
        public bool AppWants
        {
            get => _appWants;
            set { if (_appWants == value) return; _appWants = value; Refresh(); }
        }

        /// <summary>A window wants live readings while it's open; dispose the result when done.</summary>
        public IDisposable Watch()
        {
            _watchers++;
            Refresh();
            return new Release(this);
        }

        /// <summary>Settings changed: e.g. the sensor was turned off, or another port was picked.</summary>
        public void SettingsChanged()
        {
            if (_reader.Running) _reader.Start(_settings.SensorPort); // no-op unless the port changed
            ClearPosition();  // the ranges or calibration may be different now
            Refresh();
        }

        /// <summary>Forget the position, so the current one is reported again once the desk is settled.</summary>
        public void ClearPosition() => _tracker.Reset();

        public string StatusText()
        {
            switch (State)
            {
                case SensorState.Off: return "Off";
                case SensorState.NotFound:
                    return Port != null && _settings.SensorPort != null
                        ? $"Nothing on {Port}. Is the sensor plugged in?"
                        : "No sensor found. Is it plugged in?";
                case SensorState.Busy: return $"{Port} is in use by another program (an Arduino serial monitor?)";
                case SensorState.NoSensor: return $"The board on {Port} can't see its distance sensor. Check the wiring.";
                case SensorState.Connected: return $"Connected on {Port}, waiting for readings…";
                default:
                    if (!Height.HasValue) return $"Connected on {Port}";
                    string where = Position == Phase.Sit ? "sitting height" : Position == Phase.Stand ? "standing height"
                        : DeskPositionTracker.Classify(Height.Value, _settings) == null ? "between the ranges" : "settling…";
                    return $"{DeskFormat.Cm(Height.Value)} · {where} · on {Port}";
            }
        }

        private void Refresh()
        {
            bool want = (_settings.Sensor && _appWants) || _watchers > 0;
            if (want)
            {
                if (!_reader.Running) ClearReadings();
                _reader.Start(_settings.SensorPort);
            }
            else if (_reader.Running)
            {
                _reader.Stop();
                State = SensorState.Off;
                Port = null;
                ClearReadings();
                Changed?.Invoke();
            }
        }

        private void OnReading(int mm)
        {
            _smoother.Add(mm);
            _recent.Add(mm);
            if (_recent.Count > RecentCount) _recent.RemoveAt(0);
            bool moved = _tracker.Add(Height.Value, DateTime.UtcNow, _settings);
            Changed?.Invoke();
            if (moved && _tracker.Stable is Phase p) PositionChanged?.Invoke(p);
        }

        private void ClearReadings()
        {
            _smoother.Reset();
            _recent.Clear();
            _tracker.Reset();
        }

        public void Dispose() => _reader.Dispose();

        private sealed class Release : IDisposable
        {
            private SensorController _owner;
            public Release(SensorController owner) { _owner = owner; }

            public void Dispose()
            {
                var o = _owner;
                _owner = null;
                if (o == null) return;
                o._watchers--;
                o.Refresh();
            }
        }
    }
}
