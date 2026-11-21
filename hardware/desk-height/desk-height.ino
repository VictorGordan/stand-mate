// Desk height sensor: Seeed XIAO ESP32-C3 + VL53L1X time-of-flight sensor.
//
// Prints the distance the sensor measures, in millimetres, over the USB serial port (COMx on Windows), one line
// about 10 times a second:
//   1043          a reading (median of the last 5 valid measurements)
//   # ...         status/diagnostic lines; anything starting with '#' is not a reading
//
// Wiring: sensor VIN -> 3V3, GND -> GND, SDA -> D4, SCL -> D5. XSHUT and GPIO1 are left unconnected.
// Wi-Fi and Bluetooth are never started; the board only talks over the USB cable.
//
// Library: "VL53L1X" by Pololu (Arduino Library Manager).

#include <Wire.h>
#include <VL53L1X.h>

static const uint32_t PERIOD_MS = 100;   // one measurement every 100 ms
static const uint32_t BUDGET_US = 50000; // 50 ms of measuring per reading: steadier than the minimum
static const int WINDOW = 5;             // readings are the median of this many valid measurements

VL53L1X sensor;
bool sensorOk = false;
uint16_t window[WINDOW];
int filled = 0, next = 0;
uint32_t lastStatusMs = 0;

bool startSensor() {
  sensor.setTimeout(500);
  if (!sensor.init()) return false;           // also checks the chip's model ID, so a VL53L0X fails here
  sensor.setDistanceMode(VL53L1X::Long);      // up to ~4 m; a desk is 0.65-1.25 m
  sensor.setMeasurementTimingBudget(BUDGET_US);
  sensor.startContinuous(PERIOD_MS);
  filled = next = 0;
  return true;
}

uint16_t median() {
  uint16_t s[WINDOW];
  for (int i = 0; i < filled; i++) s[i] = window[i];
  for (int i = 1; i < filled; i++)            // insertion sort, at most 5 values
    for (int j = i; j > 0 && s[j - 1] > s[j]; j--) { uint16_t t = s[j]; s[j] = s[j - 1]; s[j - 1] = t; }
  return s[filled / 2];
}

void setup() {
  Serial.begin(115200);
  Wire.begin();                               // D4 = SDA, D5 = SCL on the XIAO ESP32-C3
  Wire.setClock(400000);
  delay(200);
  Serial.println("# desk-height 1");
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
  Serial.println(median());
}
