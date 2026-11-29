using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using StandMate.Core;
using StandMate.Platform;

namespace StandMate.UI
{
    /// <summary>
    /// Makes the sensor's height match the desk's own display, step by step: lower the desk, match the number, raise
    /// it, match again. The height is shown live with the new calibration, so you can see it follow the desk.
    /// Nothing is saved until Save.
    /// </summary>
    internal sealed class SensorCalibrationForm : Form
    {
        private const int ColumnWidth = 430;

        private readonly IAppHost _host;
        private readonly SensorController _sensor;
        private readonly Ui _ui;
        private readonly Font _bigFont;
        private readonly IDisposable _watch;

        private readonly Label _big, _stepTitle;
        private readonly TextBlock _state, _stepText, _error;
        private readonly DeskGauge _gauge;
        private readonly TextInput _desk;  // only ever changed by the user: the sensor never fills it in
        private readonly Button _use, _skip, _save, _restart;
        private readonly FlowLayoutPanel _deskRow, _deskHint;

        private int _step;              // 1: low height, 2: high height, 3: check and save
        private DeskCalibration _cal;   // what the live number uses
        private double _raw1, _height1;

        public SensorCalibrationForm(IAppHost host, float scale)
        {
            _host = host;
            _sensor = host.Sensor;
            _ui = new Ui(scale);
            _bigFont = new Font("Segoe UI Semibold", 40f * _ui.Scale, GraphicsUnit.Pixel);

            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = _ui.Text;
            Text = "Calibrate the sensor";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = _ui.P(24, 20, 24, 18);

            var col = _ui.Column();
            col.Controls.Add(_ui.Paragraph(
                "Make StandMate's height match your desk's display. Do it at two heights, one low and one high, " +
                "for the best match.", ColumnWidth, 10));

            _big = new Label { AutoSize = true, Font = _bigFont, ForeColor = Theme.Accent, Margin = _ui.P(0, 0, 0, 0), Text = "–" };
            _state = _ui.Label("", muted: true);
            _state.Margin = _ui.P(0, 0, 0, 6);
            _gauge = new DeskGauge(_ui, host.Settings, ColumnWidth);
            col.Controls.Add(_big);
            col.Controls.Add(_state);
            col.Controls.Add(_gauge);

            _stepTitle = new Label { AutoSize = true, Font = _ui.Section, ForeColor = Theme.Accent, Margin = _ui.P(0, 14, 0, 6), UseMnemonic = false };
            _stepText = _ui.Paragraph("", ColumnWidth, 8);
            col.Controls.Add(_stepTitle);
            col.Controls.Add(_stepText);

            _desk = _ui.TextBox("", 80);
            _desk.TextAlign = HorizontalAlignment.Center;
            var cm = _ui.Label("cm", muted: true);
            _use = _ui.Button("Use this height", (o, e) => UseThisHeight(), accent: true);
            _use.Margin = _ui.P(4, 0, 8, 0);
            _skip = _ui.Button("Skip: one height is enough", (o, e) => Finish(_cal));
            _deskRow = _ui.Row(_ui.Field("Desk shows", 92), _desk, cm, _use, _skip);
            col.Controls.Add(_deskRow);
            _deskHint = _ui.Row(_ui.Paragraph("Type the height on your desk's display, e.g. 72.4, then press Enter or " +
                                              "Use this height.", ColumnWidth, 4, _ui.Small));
            col.Controls.Add(_deskHint);

            _error = _ui.Paragraph("", ColumnWidth, 4);
            _error.ForeColor = Theme.Error;
            _error.Visible = false;
            col.Controls.Add(_error);

            _save = _ui.Button("Save", (o, e) => Save(), accent: true);
            _restart = _ui.Button("Start over", (o, e) => GoTo(1));
            var cancel = _ui.Button("Cancel", (o, e) => { DialogResult = DialogResult.Cancel; Close(); });
            var buttons = _ui.Row(_save, _restart, cancel);
            buttons.Margin = _ui.P(0, 14, 0, 0);
            col.Controls.Add(buttons);

            col.Location = new Point(Padding.Left, Padding.Top);
            Controls.Add(col);
            CancelButton = cancel;

            _sensor.Calibrating = true;
            _watch = _sensor.Watch();
            _sensor.Changed += OnSensor;
            GoTo(1);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitleBar(Handle);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e) => e.Cancel = true; // short-lived dialog: keep its size

        private void GoTo(int step)
        {
            _step = step;
            _desk.Text = "";
            _error.Visible = false;
            if (step == 1) _cal = DeskCalibration.From(_host.Settings);
            switch (step)
            {
                case 1:
                    _stepTitle.Text = "Step 1 of 2 · Lower the desk";
                    _stepText.Text = "Bring the desk down to where you sit. Once the reading says steady, type what your " +
                                     "desk's display shows.";
                    break;
                case 2:
                    _stepTitle.Text = "Step 2 of 2 · Raise the desk";
                    _stepText.Text = "Now raise it to where you stand. The big number follows the desk as it moves. " +
                                     "When it's steady, type what the desk's display shows again.";
                    break;
                default:
                    _stepTitle.Text = "Done · Check it";
                    _stepText.Text = "Move the desk up and down: the big number should now match your desk's display. " +
                                     "Save to keep it, or start over.";
                    break;
            }
            _deskRow.Visible = _deskHint.Visible = step < 3;
            _skip.Visible = step == 2;
            _save.Visible = step == 3; // flat buttons don't look disabled, so it only appears when it can be used
            _restart.Visible = step > 1;
            AcceptButton = step < 3 ? _use : _save; // Enter
            if (step < 3 && IsHandleCreated) _desk.Focus();
            OnSensor();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _desk.Focus();
        }

        private void OnSensor()
        {
            if (IsDisposed) return;
            var raw = _sensor.Raw;
            bool steady = _sensor.Steady;
            if (raw.HasValue)
            {
                double h = _cal.ToHeight(raw.Value);
                _big.Text = DeskFormat.Cm(h);
                _state.Text = (steady ? "● Steady" : "○ Moving…") + $"   ·   the sensor measures {raw.Value:0} mm";
                _gauge.Show(h, steady);
            }
            else
            {
                _big.Text = "–";
                _state.Text = _sensor.State == SensorState.Off ? "Starting the sensor…" : _sensor.StatusText();
                _gauge.Show(null, false);
            }
        }

        private void ShowError(string text)
        {
            _error.Text = text;
            _error.Visible = true;
        }

        /// <summary>The desk is steady and the user typed what its display shows: remember this point.</summary>
        private void UseThisHeight()
        {
            // Either decimal separator: "72.4" or "72,4".
            string typed = _desk.Text.Trim().Replace(',', '.');
            if (typed.EndsWith("cm", StringComparison.OrdinalIgnoreCase)) typed = typed.Substring(0, typed.Length - 2).Trim();
            if (!double.TryParse(typed, System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture, out double cm) ||
                cm * 10 < SensorRange.MinMm || cm * 10 > SensorRange.MaxMm)
            {
                ShowError($"Type the height your desk's display shows in cm, e.g. 72.4 " +
                          $"(between {SensorRange.MinMm / 10} and {SensorRange.MaxMm / 10}).");
                _desk.Focus();
                return;
            }
            if (!_sensor.Raw.HasValue)
            {
                ShowError("There's no reading from the sensor yet.");
                return;
            }
            if (!_sensor.Steady)
            {
                ShowError("The desk is still moving (or the reading is unsettled). Wait until it says steady, then try again.");
                return;
            }
            _error.Visible = false;
            double raw = DeskFormat.Median(_sensor.Recent.Skip(Math.Max(0, _sensor.Recent.Count - 8)));
            double height = Math.Round(cm * 10, 1);
            if (_step == 1)
            {
                _raw1 = raw;
                _height1 = height;
                _cal = DeskCalibration.OnePoint(raw, height);
                GoTo(2);
                return;
            }
            if (DeskCalibration.TryTwoPoint(_raw1, _height1, raw, height, out var cal, out string error))
                Finish(cal);
            else ShowError(error);
        }

        private void Finish(DeskCalibration cal)
        {
            _cal = cal;
            GoTo(3);
        }

        private void Save()
        {
            var s = _host.Settings;
            s.SensorScale = _cal.Scale;
            s.SensorOffsetMm = _cal.OffsetMm;
            s.SensorCalibrated = true;
            _host.SettingsChanged(false);
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _sensor.Changed -= OnSensor;
            _sensor.Calibrating = false;
            _watch.Dispose();
            _sensor.ClearPosition(); // report the desk's position afresh with the saved calibration
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _bigFont.Dispose();
                _ui.Dispose();
            }
        }
    }
}
