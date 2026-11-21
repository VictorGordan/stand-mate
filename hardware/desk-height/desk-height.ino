// Desk height sensor: Seeed XIAO ESP32-C3 + VL53L1X time-of-flight sensor.
//
// Prints the distance the sensor measures, in millimetres, over the USB serial port (COMx on Windows), one line
// 5 times a second:
//   1043          a reading (trimmed mean of the last 9 valid measurements, see below)
//   # ...         status/diagnostic lines; anything starting with '#' is not a reading
//
// Wiring: sensor VIN -> 3V3, GND -> GND, SDA -> D4, SCL -> D5. XSHUT and GPIO1 are left unconnected.
// Wi-Fi and Bluetooth are never started; the board only talks over the USB cable.
//
// Library: "VL53L1X" by Pololu (Arduino Library Manager).

#include <Wire.h>
#include <VL53L1X.h>

// Steadiness over speed: a desk moves slowly, so each measurement can take its time.
static const uint32_t BUDGET_US = 150000; // 150 ms of measuring per reading (the longer, the less noise)
static const uint32_t PERIOD_MS = 200;    // a bit more than the budget, or the sensor skips every other one
static const int WINDOW = 9;              // the last 9 measurements (about 1.8 s)...
static const int TRIM = 2;                // ...minus the 2 highest and 2 lowest, averaged

VL53L1X sensor;
bool sensorOk = false;
uint16_t window[WINDOW];
int filled = 0, next = 0;
uint32_t lastStatusMs = 0;

bool startSensor() {
  sensor.setTimeout(500);
  if (!sensor.init()) return false;           // also checks the chip's model ID, so a VL53L0X fails here
  // Medium: up to ~3 m, and less noisy than Long at desk distances (0.6-1.3 m). Short only reaches ~1.3 m.
  sensor.setDistanceMode(VL53L1X::Medium);
  sensor.setMeasurementTimingBudget(BUDGET_US);
  sensor.startContinuous(PERIOD_MS);
  filled = next = 0;
  return true;
}

// Trimmed mean: sort, drop the outliers at both ends, average the rest. Steadier than a median (which jumps
// between neighbouring values) and still ignores the odd wild measurement. While the window is still filling,
// it's the median.
uint16_t smoothed() {
  uint16_t s[WINDOW];
  for (int i = 0; i < filled; i++) s[i] = window[i];
  for (int i = 1; i < filled; i++)            // insertion sort, at most 9 values
    for (int j = i; j > 0 && s[j - 1] > s[j]; j--) { uint16_t t = s[j]; s[j] = s[j - 1]; s[j - 1] = t; }
  if (filled < WINDOW) return s[filled / 2];
  uint32_t sum = 0;
  for (int i = TRIM; i < WINDOW - TRIM; i++) sum += s[i];
  int n = WINDOW - 2 * TRIM;
  return (sum + n / 2) / n;                   // rounded
}

void setup() {
  Serial.begin(115200);
  Wire.begin();                               // D4 = SDA, D5 = SCL on the XIAO ESP32-C3
  Wire.setClock(400000);
  delay(200);
  Serial.println("# desk-height 2");
}

void loop() {
  if (!sensorOk) {
    sensorOk = startSensor();
    if (!sensorOk) {
      Serial.println("# sensor not found (check wiring)");
      delay(1000);
      return;
    }
    Serial.println("# sensor ready");
    lastStatusMs = millis();
  }

  if (!sensor.dataReady()) {
    // No data for a while means the sensor went away (loose wire): start over.
    if (millis() - lastStatusMs > 2000) {
      Serial.println("# sensor stopped responding");
      sensorOk = false;
      lastStatusMs = millis();
    }
    delay(5);
    return;
  }
  lastStatusMs = millis();

  uint16_t mm = sensor.read(false);
  if (sensor.ranging_data.range_status != VL53L1X::RangeValid) return;  // nothing in range or a noisy echo

  window[next] = mm;
  next = (next + 1) % WINDOW;
  if (filled < WINDOW) filled++;
  Serial.println(smoothed());
}
