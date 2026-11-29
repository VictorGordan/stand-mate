# StandMate 立つ・座る

A small lightweight app that helps you make use of your standing desk!
When it's time for you to stretch your chicken legs or hunker down, a GIF of your choice will play on your screen, accompanied by a sound of your preference.

- lives in the tray so it's out of sight
- can start automatically on boot-up
- only connects to the internet when you want to update the app
- NO annoying Windows notifications, no telemetry, no accounts
- consumes a dozen or so MB of RAM and virtually no CPU processing power
- it's just a **cute** little app (づ ◕‿◕ )づ

## Install

Download `StandMate-Setup.exe` from the repo's **Releases** page and run it.
Windows SmartScreen may warn about an unknown publisher because the installer isn't code-signed: choose
*More info → Run anyway*.

## Uninstall

It uninstalls like any other Windows program, from Control Panel!

Uninstalling keeps your mates and settings; you'll have to delete those manually. You can see their locations below in the Mates section.

## Using it

The app lives hidden at the right of your taskbar in the tray. The app will display either 座 for sitting, or 立 for standing (or 休 during a break).

<img src="screenshots/taskbar-tray.png" width="20%">

Hovering over it will display the amount of time left.

<img src="screenshots/hovering-over.png" width="20%">

Right click the icon and some settings will appear.

<img src="screenshots/quick-menu.png" width="20%">

Left click and the app with all settings will pop up.

<img src="screenshots/app.png" width="50%">

- Schedule: allows you to select how you want the timer to work
- Breaks: optional breaks away from the desk, with their own GIFs and sounds
- Mates: you can select your GIF sets here
- Popup: customize where you want the popup to appear and how
- Sensor: an optional desk height sensor (see [Desk height sensor](#desk-height-sensor-optional))
- General: app-level settings

### Updating

Settings › General › **Check for updates**. If there's a newer version, **Update to x.y.z** downloads it, installs it
silently and brings StandMate straight back. Settings and mates are always kept. For minor and patch updates
(e.g. 1.2 → 1.3) the running timer carries on as well: *7 min of standing left* is still 7 min afterwards. A major
update (e.g. 1.x → 2.0) starts the timer fresh.

To go back to an older version, open the **Version x.y.z** list next to *Check for updates* and pick one. It's checked
and installed the same way as an update. First you're asked whether to back up your settings and mates (into
`%APPDATA%\StandMate\backups\`). Older versions drop what they don't know about when they save, like the break
settings; with a backup, those come back as soon as you update to the version you left (or a newer one). Changes you
make in the older version to settings both versions have carry over either way.

### Modes

| Mode | How it cycles |
|---|---|
| Fixed | same sit and stand lengths on repeat (presets 45/15, 30/30, 50/10, 20/10) |
| Sequence | your own loop, e.g. `sit 30, stand 10, sit 50, stand 15` |
| On the clock | stand at the same minute every hour, e.g. :50 to :00 |
| Progressive | sitting time is fixed, but standing starts short and grows longer each cycle, up to a maximum; obviously resets daily xD |
| Random | each sit and stand lasts a random length of time (within a selected range) |

### Breaks

Off by default: turn them on in Settings › Breaks. Every so often StandMate tells you to step away from the desk for a
few minutes (5 by default), and tells you again when the break is over. Pick a mode:

- **Every few minutes**: after X minutes of sitting and standing (pauses and time away don't count). The sit/stand countdown waits during
  the break and carries on afterwards. A break that falls close to a switch takes that switch's place.
- **Every few switches**: e.g. every 2nd switch between sitting and standing becomes a break. Once it's over, you switch.

The break runs whether or not you touch the PC. When it's over, a second popup waits for your click; right-click it
for a longer break. Right-click the first popup to snooze or skip a break. If away detection is on, being away for at
least a break's length counts as a break. You can also take a break any time from the tray menu, and end it early
there.

Each mate has its own GIF and sound for the start and the end of a break: while breaks are on, the mate editor shows them
below standing and sitting, and Settings › Mates can preview them. A mate without any (e.g. one made before breaks
existed) plays two default sounds and shows no GIF.

### Starting, sleeping, and being away

- **Fresh start:** whenever StandMate starts (e.g. Windows boots) or the PC wakes from sleep/hibernation, a new cycle
  begins with your choice of **sitting or standing** (Settings › Schedule › *Start with*). *On the clock* follows the
  clock instead: waking up inside the stand window brings up the stand reminder straight away.
- **Away** (on by default, Settings › Schedule): after *N* minutes (5 by default) with no mouse/keyboard input,
  the countdown pauses until you're back. You have to options for your idle time:
  - *Rewind to my last input, then pause*: the idle minutes don't count; you come back to the time that was left
    when you last touched the PC
  - *Just pause*: the countdown stops when the idle time is noticed; the idle minutes count!

  Note: *On the clock* mode can't pause, so a reminder that pops up while you're away, waits for your input
- **Fullscreen:** reminders show even while you're in a game or a fullscreen video. If you'd rather they wait until
  it closes, turn on *Disable reminders when in fullscreen mode* (Settings › Popup). The timer keeps running, and a
  reminder that comes due shows as soon as you leave fullscreen

### Popup placement

Settings › Popup: pick the desired screen, a corner/edge from the 3×3 grid, or
**Place by dragging…** to drag the popup anywhere (double-click to save); the size of the GIF, the font and size of
the text, and the volume of the sound are also adjustable here

### Stats

Settings › Stats (off by default): turn on *Record how long I sit and stand* and StandMate keeps a record of each day,
taken from what it's doing: **standing**, **sitting**, on a **break**, or **away**. Away only counts with away detection
on (Settings › Schedule); with it off, idle time counts as whatever you're doing. Nothing is recorded while StandMate
is paused, closed, or the PC is asleep.

The page shows a calendar of the month, each day deeper in colour the larger its standing share (standing out of
standing and sitting; breaks and away don't count). Click a day for its numbers and a timeline of when you sat, stood,
took a break or were away. *Keep* sets how long days are kept (forever by default). Turning recording off keeps what's
recorded; *Delete all records…* removes it. The records stay on your PC, one file per month in the `stats` folder next
to your settings.

### Themes

Settings › Theme: **Sakura** (pink, the default), **Minty**, **Lavender**, **Sky** or **Lemon**. The theme colours the
settings window (and its icon in the title bar and taskbar), the popups, the menus and the tray icons. The icon of
StandMate.exe itself, in Explorer and the Start menu, stays Sakura.

## Mates (your own GIFs and sound effects)

A **mate** is a GIF + sound (+ optional caption) set for **standing up**, and for **sitting down** (and, if you use
breaks, for the start and end of a break).
The app comes with a simple default mate. Make your own in Settings › Mates › **New…**: choose any GIF (PNGs/JPGs work too)
and a WAV/MP3/WMA sound file for sitting and standing.

Mates live in `%APPDATA%\StandMate\mates\<name>\` as plain files plus a `mate.json`:

```json
{
  "name": "StandMate",
  "stand": { "image": "stand.gif", "sound": "stand.wav", "caption": "Stand up and stretch" },
  "sit":   { "image": "sit.gif",   "sound": "sit.wav",   "caption": "Take a seat" },
  "breakStart": { "image": "break-start.gif", "sound": "break-start.wav", "caption": "Time for a break" },
  "breakEnd":   { "image": "break-end.gif",   "sound": "break-end.wav",   "caption": "Break's over" }
}
```

`breakStart` and `breakEnd` are optional: without them, the default break sounds play.

Settings are in `%APPDATA%\StandMate\settings.json`.

## Desk height sensor (optional)

A small distance sensor under your desk lets StandMate see whether the desk is at sitting or standing height. A
reminder can then go away by itself once you've raised or lowered the desk. StandMate can also follow the desk:
moving it switches between sitting and standing and restarts the countdown, even without a reminder.

The sensor plugs into your PC over USB, which powers it and carries the readings. It doesn't use Wi-Fi, Bluetooth or
any other app, and StandMate only listens to it. Building one takes about 15 € in parts and four soldered wires.

### What to buy

| Part | Notes |
|---|---|
| **Seeed Studio XIAO ESP32-C3** | The microcontroller: 21 × 18 mm, USB-C. StandMate finds it automatically. |
| **VL53L1X time-of-flight sensor breakout** | Get a board that takes 3.3–5 V on VIN (it has its own regulator and level shifting), e.g. [Adafruit 3967](https://www.adafruit.com/product/3967) or a generic "VL53L1X ToF" module that says 3.3–5 V. |
| **USB-C data cable** | Some cheap cables only charge; those won't show up on the PC. |
| 4 short wires, solder, a soldering iron | |
| *Optional:* two 4.7 kΩ resistors | Only if the sensor isn't found: see [Troubleshooting](#troubleshooting). |

Make sure the sensor really is a **VL53L1X**. Cheap boards (often sold as "GY-530") are the older **VL53L0X**, and
the firmware won't accept it.

`hardware/sensor_case.stl` is a 3D-printable case (41 × 28 × 10 mm), if you have access to a printer.

### Wiring

Solder four wires between the boards:

| Sensor | XIAO ESP32-C3 |
|---|---|
| VIN | 3V3 |
| GND | GND |
| SDA | D4 |
| SCL | D5 |

#### Front

<img src="screenshots/front_hardware.JPEG" width="25%">

#### Back

<img src="screenshots/back_hardware.JPEG" width="25%">

Leave the sensor's **XSHUT** and **GPIO1** pins unconnected, and don't use the XIAO's 5V pin. Check the pin labels
on both boards before soldering: the XIAO's are printed on its underside.

### Flashing the firmware

The firmware is [hardware/desk-height/desk-height.ino](hardware/desk-height/desk-height.ino). It prints the measured
distance in millimetres over USB, 5 times a second.

1. Install the [Arduino IDE](https://www.arduino.cc/en/software) (version 2).
2. **Board support:** open *Tools › Board › Boards Manager*, search for **esp32** and install
   **esp32 by Espressif Systems**. (Tested with 3.3.3. If it doesn't show up, add
   `https://espressif.github.io/arduino-esp32/package_esp32_index.json` under *File › Preferences › Additional boards
   manager URLs* first.)
3. **Library:** open *Tools › Manage Libraries*, search for **VL53L1X** and install the one **by Pololu**.
4. Open `hardware/desk-height/desk-height.ino` (the IDE wants it in a folder called `desk-height`, which it already is).
5. Plug in the XIAO. In *Tools*, set:
   - *Board:* **XIAO_ESP32C3** (under esp32)
   - *Port:* the new COM port that appeared when you plugged it in
   - *USB CDC On Boot:* **Enabled** (the readings go out over USB only with this on)
6. Click **Upload** (→). It's done when the IDE says *Hard resetting via RTS pin…*.
7. **Check it:** open *Tools › Serial Monitor* at **115200** baud. You should see `# sensor ready`, followed by a
   number every 0.2 s, the distance in mm. Point the sensor at something and move it: the number should follow.
   **Close the Serial Monitor afterwards**, because StandMate can't read the port while the IDE has it open.

If you prefer the command line, with [arduino-cli](https://arduino.github.io/arduino-cli/):

```powershell
arduino-cli core install esp32:esp32
arduino-cli lib install VL53L1X
arduino-cli compile -b esp32:esp32:XIAO_ESP32C3:CDCOnBoot=cdc hardware/desk-height
arduino-cli upload  -b esp32:esp32:XIAO_ESP32C3:CDCOnBoot=cdc -p COM8 hardware/desk-height   # your port
```

### Mounting

Fix the sensor to the underside of the desktop (or the frame that moves with it), facing straight down at the floor,
so the distance changes as the desk goes up and down. Keep it away from where your legs, chair and cables are: the
beam is about 27° wide, so at 1 m it sees a patch of floor about 50 cm across. The back of the desk works well. Run
the USB cable to your PC.

### Setting it up in StandMate

1. Settings › **Sensor** › turn on *Use a desk height sensor*. *Port* can stay on *Find it automatically*.
2. **Calibrate…**: lower the desk to sitting height, wait until the reading says *Steady*, and type the height your
   desk's display shows. Then do the same at standing height. Afterwards StandMate's heights match your desk's
   display. (Without a display, measure from the floor to the top of the desk.)
3. Set the **Sitting** and **Standing** ranges. Heights in between count as neither, e.g. while the desk is moving.
4. Choose the behaviour:
   - *Sensor always reads height*: StandMate follows the desk at all times. When it's off, the sensor is only read
     while a reminder is on screen.
   - *Dismiss reminders automatically by the desk's height*: a reminder goes away once the desk reaches the height it
     asks for.

### Troubleshooting

| What the Sensor page says | What to do |
|---|---|
| *No sensor found* | Check that the XIAO is plugged in with a data cable and shows up as a COM port in Device Manager. |
| *COMx is in use by another program* | Close the Arduino Serial Monitor (or any other program reading the port). |
| *The board on COMx can't see its distance sensor* | Check the four wires. If they're right, the sensor board may lack I2C pull-up resistors: add a 4.7 kΩ resistor from SDA to 3V3 and another from SCL to 3V3. Also check it's a VL53L1X, not a VL53L0X. |
| Readings jump around | Something is in the beam (legs, chair, cables). Move the sensor so it sees open floor. |

If uploading fails with *No serial data received* or the port disappears, hold the XIAO's **B** (boot) button while
plugging it in, then upload again.

## Privacy

Away detection uses only the Windows function `GetLastInputInfo`, which returns *when* the last input happened
(a single number). StandMate never sees which keys you press or where your mouse is: it installs no keyboard/mouse
hooks, uses no raw input, and records none of it. Stats, if you turn them on, keep only how long you sat, stood, took
breaks and were away, in the settings folder. Errors, if any, go to a local `error.log` in the settings folder.

The desk height sensor, if you use one, is read over its USB serial port only. StandMate never sends anything to it.

Network: the only network code is the update check (`src/StandMate/Platform/UpdateClient.cs`), and it runs only when
you press *Check for updates* or *Update now*, or open the version list. It makes plain HTTPS downloads from the
project's GitHub releases (and, for the version list, GitHub's public list of releases) with a generic
`StandMate/<version>` user agent, and sends nothing about you or your PC.

## Building from source

Needs the [.NET SDK](https://dotnet.microsoft.com/download) (8 or newer; it targets .NET Framework 4.8) and
[Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
winget install Microsoft.DotNet.SDK.10
winget install JRSoftware.InnoSetup
powershell -ExecutionPolicy Bypass -File build.ps1      # -> dist\StandMate-Setup.exe
```

`build.ps1` runs the tests, publishes the app and builds the installer (its version comes from `<Version>` in
`src/StandMate/StandMate.csproj`).

For development, `StandMate.exe --fast` treats minutes as seconds (and "away" as 10 s of no input) so you can watch
a whole cycle quickly. `--update-url <url>` reads `latest.json` from another place (e.g. a local test server) instead
of GitHub; the signature is still required.

```
src/StandMate/Core       schedule engine, modes, breaks, settings, mates (pure logic, unit-tested)
src/StandMate/Platform   Win32 bits: idle time, fullscreen, audio (MCI), autostart
src/StandMate/UI         tray icons, popup, settings, mate editor
tests/StandMate.Tests    xUnit tests for the engine and modes
installer/               Inno Setup script
hardware/                desk height sensor firmware (Arduino) and case
tools/                   release key generator, icon generator
```

## License

- **Code:** [GNU General Public License v3.0](LICENSE). You may use, modify and share it, but versions you distribute
  must stay open source under the same license.
- **Default mate art:** © Victor Gordan, [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). Free to
  share and adapt with credit, but not for commercial use.
- **Sounds:** Kenney, CC0 (public domain).

## Credits

See [CREDITS.md](CREDITS.md).
