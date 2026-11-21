using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using StandMate.Core;

namespace StandMate.Platform
{
    internal enum SensorState
    {
        Off,
        /// <summary>No sensor board plugged in (or none on the chosen port).</summary>
        NotFound,
        /// <summary>The port is open by another program (e.g. the Arduino IDE's serial monitor).</summary>
        Busy,
        /// <summary>Connected, waiting for readings.</summary>
        Connected,
        /// <summary>The board is there, but it says its distance sensor isn't answering (wiring).</summary>
        NoSensor,
        /// <summary>Readings are coming in.</summary>
        Reading,
    }

    /// <summary>
    /// Reads the desk height sensor (hardware/desk-height) from its USB serial port on a background thread: one
    /// distance in mm per line. Only listens: nothing is ever sent to the board. Local USB only, no network.
    ///
    /// Uses the Win32 serial API directly: .NET Framework's SerialPort can crash the process when a USB serial
    /// device is unplugged while open.
    /// </summary>
    internal sealed class DeskSensor : IDisposable
    {
        /// <summary>Espressif's USB vendor ID: the XIAO ESP32-C3's built-in USB serial.</summary>
        private const string EspressifVid = "VID_303A";

        private readonly Action<Action> _post;
        private Worker _worker;

        /// <summary>A distance in mm. Raised on the UI thread.</summary>
        public event Action<int> Reading;
        /// <summary>State and port. Raised on the UI thread.</summary>
        public event Action<SensorState, string> StateChanged;

        public DeskSensor(Action<Action> post) { _post = post; }

        public bool Running => _worker != null;

        /// <summary>Starts reading <paramref name="port"/>, or the first ESP32 board found when null. Restarts if the port changed.</summary>
        public void Start(string port)
        {
            if (_worker != null && string.Equals(_worker.ConfiguredPort, port, StringComparison.OrdinalIgnoreCase)) return;
            Stop();
            _worker = new Worker(this, port);
            _worker.Start();
        }

        public void Stop()
        {
            var w = _worker;
            _worker = null;
            w?.Stop();
        }

        public void Dispose() => Stop();

        // ---------------- ports ----------------

        /// <summary>The serial ports present right now, e.g. ("COM8", true) where true means an ESP32 board.</summary>
        public static List<(string Port, bool Esp32)> ListPorts()
        {
            var esp = EspressifPorts();
            var result = new List<(string, bool)>();
            foreach (var p in PresentPorts()) result.Add((p, esp.Contains(p)));
            result.Sort((a, b) => PortNumber(a.Item1).CompareTo(PortNumber(b.Item1)));
            return result;
        }

        /// <summary>The first ESP32 board's port that is plugged in, or null.</summary>
        public static string FindBoard()
        {
            foreach (var p in ListPorts()) if (p.Esp32) return p.Port;
            return null;
        }

        private static int PortNumber(string port) =>
            port != null && port.StartsWith("COM", StringComparison.OrdinalIgnoreCase) && int.TryParse(port.Substring(3), out int n) ? n : int.MaxValue;

        /// <summary>Ports Windows lists as present (HKLM\HARDWARE\DEVICEMAP\SERIALCOMM).</summary>
        private static HashSet<string> PresentPorts()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM"))
                    if (k != null)
                        foreach (var name in k.GetValueNames())
                            if (k.GetValue(name) is string port && port.Length > 0) set.Add(port);
            }
            catch (Exception) { }
            return set;
        }

        /// <summary>Ports that belong to Espressif USB devices (plugged in now or before).</summary>
        private static HashSet<string> EspressifPorts()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB"))
                {
                    if (usb == null) return set;
                    foreach (var dev in usb.GetSubKeyNames())
                    {
                        if (!dev.StartsWith(EspressifVid, StringComparison.OrdinalIgnoreCase)) continue;
                        using (var devKey = usb.OpenSubKey(dev))
                        {
                            if (devKey == null) continue;
                            foreach (var inst in devKey.GetSubKeyNames())
                                using (var p = devKey.OpenSubKey(inst + @"\Device Parameters"))
                                    if (p?.GetValue("PortName") is string port && port.Length > 0) set.Add(port);
                        }
                    }
                }
            }
            catch (Exception) { }
            return set;
        }

        // ---------------- the reading thread ----------------

        private sealed class Worker
        {
            private readonly DeskSensor _owner;
            private readonly Thread _thread;
            private volatile bool _stop;
            private bool _logged;
            private SensorState _reported = SensorState.Off;
            private string _reportedPort;

            public string ConfiguredPort { get; }

            public Worker(DeskSensor owner, string port)
            {
                _owner = owner;
                ConfiguredPort = port;
                _thread = new Thread(Run) { IsBackground = true, Name = "StandMate desk sensor" };
            }

            public void Start() => _thread.Start();

            public void Stop()
            {
                _stop = true;
                // Reads time out every 200 ms, so this is quick; the port must be closed before it's opened again.
                if (Thread.CurrentThread != _thread) _thread.Join(1000);
            }

            private void Report(SensorState state, string port)
            {
                if (_stop || (state == _reported && port == _reportedPort)) return;
                _reported = state;
                _reportedPort = port;
                _owner._post(() => { if (_owner._worker == this) _owner.StateChanged?.Invoke(state, port); });
            }

            private void Wait(int ms)
            {
                for (int i = 0; i < ms / 100 && !_stop; i++) Thread.Sleep(100);
            }

            private void Run()
            {
                while (!_stop)
                {
                    string port = ConfiguredPort ?? FindBoard();
                    if (port == null || !PresentPorts().Contains(port))
                    {
                        Report(SensorState.NotFound, port);
                        Wait(2000);
                        continue;
                    }
                    try { ReadPort(port); }
                    catch (Exception ex)
                    {
                        if (!_logged) Program.LogError(ex); // once: it retries every couple of seconds
                        _logged = true;
                        Report(SensorState.NotFound, port);
                    }
                    if (!_stop) Wait(1500); // unplugged or failed: try again shortly
                }
            }

            private void ReadPort(string port)
            {
                using (var h = CreateFile(@"\\.\" + port, GENERIC_READ | GENERIC_WRITE, 0, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid)
                    {
                        int err = Marshal.GetLastWin32Error();
                        Report(err == ERROR_ACCESS_DENIED ? SensorState.Busy : SensorState.NotFound, port);
                        return;
                    }
                    Configure(h);
                    Report(SensorState.Connected, port);

                    var buffer = new byte[512];
                    var line = new StringBuilder();
                    var lastData = DateTime.UtcNow;
                    while (!_stop)
                    {
                        if (!ReadFile(h, buffer, (uint)buffer.Length, out uint read, IntPtr.Zero))
                            return; // unplugged
                        if (read == 0)
                        {
                            if ((DateTime.UtcNow - lastData).TotalSeconds > 3) Report(SensorState.Connected, port);
                            continue;
                        }
                        lastData = DateTime.UtcNow;
                        for (int i = 0; i < read; i++)
                        {
                            char c = (char)buffer[i];
                            if (c == '\n') { Handle(line.ToString(), port); line.Clear(); }
                            else if (c != '\r' && line.Length < 200) line.Append(c);
                        }
                    }
                }
            }

            private void Handle(string text, string port)
            {
                if (SensorLine.TryParse(text, out int mm))
                {
                    Report(SensorState.Reading, port);
                    _owner._post(() => { if (_owner._worker == this) _owner.Reading?.Invoke(mm); });
                }
                else if (SensorLine.IsStatus(text) && text.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0)
                    Report(SensorState.NoSensor, port);
            }

            private static void Configure(SafeFileHandle h)
            {
                var dcb = new DCB { DCBlength = (uint)Marshal.SizeOf(typeof(DCB)) };
                if (!GetCommState(h, ref dcb)) throw new Win32Exception();
                dcb.BaudRate = 115200;
                dcb.ByteSize = 8;
                dcb.Parity = 0;     // none
                dcb.StopBits = 0;   // one
                // fBinary, DTR on (the ESP32's USB serial sends when the port is "open"); RTS off, no flow control.
                // DTR on + RTS off never resets the board.
                dcb.Flags = 0x1 | (DTR_CONTROL_ENABLE << 4);
                if (!SetCommState(h, ref dcb)) throw new Win32Exception();

                var t = new COMMTIMEOUTS
                {
                    // Return as soon as anything arrived, or after 200 ms with nothing.
                    ReadIntervalTimeout = uint.MaxValue,
                    ReadTotalTimeoutMultiplier = uint.MaxValue,
                    ReadTotalTimeoutConstant = 200,
                };
                if (!SetCommTimeouts(h, ref t)) throw new Win32Exception();
                PurgeComm(h, PURGE_RXCLEAR); // drop old lines the board queued while nobody was listening
            }
        }

        // ---------------- Win32 ----------------

        private const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, OPEN_EXISTING = 3;
        private const int ERROR_ACCESS_DENIED = 5;
        private const uint DTR_CONTROL_ENABLE = 1;
        private const uint PURGE_RXCLEAR = 0x0008;

        [StructLayout(LayoutKind.Sequential)]
        private struct DCB
        {
            public uint DCBlength;
            public uint BaudRate;
            public uint Flags;
            public ushort wReserved;
            public ushort XonLim;
            public ushort XoffLim;
            public byte ByteSize;
            public byte Parity;
            public byte StopBits;
            public sbyte XonChar;
            public sbyte XoffChar;
            public sbyte ErrorChar;
            public sbyte EofChar;
            public sbyte EvtChar;
            public ushort wReserved1;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct COMMTIMEOUTS
        {
            public uint ReadIntervalTimeout;
            public uint ReadTotalTimeoutMultiplier;
            public uint ReadTotalTimeoutConstant;
            public uint WriteTotalTimeoutMultiplier;
            public uint WriteTotalTimeoutConstant;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
                                                        uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetCommState(SafeFileHandle h, ref DCB dcb);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetCommState(SafeFileHandle h, ref DCB dcb);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetCommTimeouts(SafeFileHandle h, ref COMMTIMEOUTS t);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool PurgeComm(SafeFileHandle h, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(SafeFileHandle h, byte[] buffer, uint toRead, out uint read, IntPtr overlapped);
    }
}
