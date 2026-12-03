<p align="center"><img src="docs/icon.png" width="128" alt="Power Meter app icon"></p>

# Power Meter

An app for **macOS** (menu bar) and **Windows** (system tray) that shows the live readings of a
**Growatt INFINITY 1000** portable power station over Bluetooth, so you don't have to open the
Android app to check on it.

> Unofficial: not affiliated with or endorsed by Growatt. The app only reads from the station and
> never sends it commands.

<p align="center"><img src="docs/screenshot.png" width="321" alt="The Power Meter panel on macOS: battery at 100% on grid, 105 W AC input, 96 W AC output, battery voltage, current, power and temperature"></p>

<p align="center"><img src="docs/windows-screenshot.png" width="720" alt="Power Meter on Windows: a battery gauge at 100% on grid, a power-flow diagram from grid and solar through the station to AC and USB out, input, output and battery cards, and a chart of the last 30 minutes"></p>

## Features

- **Menu bar:** battery % and output watts at a glance (`86% · 121 W`), with an icon that shows
  whether the station is on grid, charging or on battery.
- **Panel:** battery % with its status and the time left on battery; AC input; AC, USB and total
  output; battery voltage, current, power and temperature.
- **Alerts:** power outage, power restored, and battery at 20% and 10%.
- **Stays connected:** reconnects on its own when the station comes back in range.
- **Shares the station:** the station accepts one Bluetooth connection at a time, so **Release for
  Android App** hands it over to the Android app; **Reconnect** takes it back.

On **Windows**, Power Meter lives in the system tray: a live battery icon (green, amber or red, with
a bolt while charging), a tooltip such as `95% · 94 W · On Battery`, and a summary panel on click.
It also has a full window with an animated power-flow diagram and a chart of the last 30 minutes,
follows the Windows light or dark theme, and updates itself from this repository's releases.

## Install

Both apps are on the [Releases](https://github.com/hamed-pourshafiee/growatt_power_metrics/releases)
page: the Mac releases are tagged `v<version>`, the Windows ones `windows-v<version>`.

### Mac

You need a Mac with Apple Silicon running macOS 14 or later.

1. Download `PowerMeter-<version>.dmg` from the latest `v<version>` release.
2. Open it and drag **Power Meter** to **Applications**.
3. The app isn't notarized by Apple, so macOS blocks the first launch. Open
   **System Settings → Privacy & Security** and click **Open Anyway**. Alternatively, run
   `xattr -dr com.apple.quarantine /Applications/PowerMeter.app` in Terminal.
4. Allow Bluetooth and notifications when asked. Readings appear in the menu bar within a few
   seconds.

### Windows

You need Windows 10 (version 2004 or later) or Windows 11 with Bluetooth. Nothing else: the app
brings its own .NET runtime, and installs for your account only, without administrator rights.

1. Download `GrowattPowerMeter-win-Setup.exe` from the latest `windows-v<version>` release and run it.
2. The installer isn't signed, so Windows SmartScreen may say it "prevented an unrecognized app
   from starting". Click **More info**, then **Run anyway**.
3. Power Meter opens and finds the station by itself. It installs to
   `%LOCALAPPDATA%\GrowattPowerMeter`, with shortcuts on the desktop and in the Start menu.

Updates download in the background. The app's **Settings → Updates** shows when one is ready, and
a downloaded update also installs itself the next time the app starts. To remove the app, open
Windows **Settings → Apps → Installed apps**, then **Power Meter → Uninstall**. Your settings and
recordings are kept.

## Using it

On Windows the same controls are in the window and in the tray icon's panel and right-click menu.
Closing the window keeps Power Meter running in the tray so it can still warn you of an outage;
**Quit** in the tray menu ends it. Windows adds **Start Minimised**, **Theme** (System, Dark or
Light) and **Updates** to Settings.

- Click the menu-bar item to open the panel. "Updated 1 s ago" at the bottom shows the readings are
  live.
- **Settings…**
  - **Battery Capacity (Wh):** used for the time-left estimate. It defaults to 1000 Wh.
  - **Outage Alerts** and **Low Battery Alerts:** turn each kind of notification on or off.
  - **Send Test Alert:** checks that macOS lets the app post notifications. If it says they're
    blocked, use **Open Notification Settings**.
  - **Launch at Login.**
- **Record Raw Frames** saves the station's raw Bluetooth data to
  `~/Library/Logs/PowerMeter/` on a Mac, or `%LOCALAPPDATA%\PowerMeter\Logs` on Windows. It's only
  needed for decoding more fields (see Contributing).

## How it works

The station advertises over Bluetooth Low Energy as `YIchu:<id>`. No pairing is needed. Once the
app subscribes to characteristic `0xABF1` (service `0xABF0`), the station sends four frames about
once a second without being asked:

```
"W" "L" | 00 10 | type (1) | length (2, big-endian) | payload | CRC-16/MODBUS (2, little-endian)
```

| Frame | Reading | Encoding |
|---|---|---|
| `0x53` | Battery % | `payload[0]` |
| `0x53` | Battery current | `payload[6..9]`, signed, × 0.01 A (negative = discharging) |
| `0x53` | Battery temperature | `payload[30..31]`, signed, × 0.1 °C |
| `0x53` | Battery voltage | `payload[51..52]` × 0.01 V |
| `0x51` | Input total, AC input | tag `0xAA`, bytes 0–1 and 2–3, W |
| `0x51` | Output total, AC output | tag `0xAA`, bytes 8–9 and 10–11, W (USB = total − AC) |

Frame `0x51` is a list of tag-length-value blocks. Every field was checked against the Android
app or a known load. The full table, including the evidence and the fields not decoded yet, is in
[project-docs/plan.md](project-docs/plan.md) §3.

The app tells grid from battery by AC input: watts coming in mean grid, none coming in while the
battery discharges means an outage. A change must hold for 15 seconds before it counts, so a short
load spike doesn't trigger an alert.

## Build from source

The Windows app is a .NET 10 / WPF solution in [`windows/`](windows/); see
[windows/README.md](windows/README.md) for how to build, test, run and release it. The rest of this
section is about the Mac app.

The Mac app is a Swift package. It builds with the Xcode Command Line Tools alone
(`xcode-select --install`), without Xcode.

```sh
scripts/test.sh                  # run the tests
scripts/build-app.sh             # build and sign dist/PowerMeter.app (ad hoc)
scripts/install.sh               # move it to ~/Applications and open it
scripts/make-dmg.sh              # build the release DMG
swift run PowerMeter --headless  # print live readings in the terminal, no menu bar
```

Use `scripts/test.sh` rather than bare `swift test`. With only the Command Line Tools, the build
sometimes can't find the Swift Testing macro plugin, and the script points the compiler at it.
[CLAUDE.md](CLAUDE.md) lists this and the project's other toolchain notes.

**Layout**
- `Sources/PowerMeterCore`: frame parsing, decoding, grid/battery detection, alert rules and the
  time-left estimate. It's plain Swift with no Bluetooth or UI code, so it's fully tested,
  including replays of data recorded from a real station.
- `Sources/PowerMeter`: the app: Bluetooth client, notifications, recorder and the SwiftUI
  menu-bar panel.
- `windows/`: the Windows app, a port of the above to C#: `PowerMeter.Core` (the same logic and
  tests) and `PowerMeter.App` (WPF window, tray, toasts, Bluetooth, installer).
- `scripts/protocol`: Python tools used to work out the protocol (`pip install bleak`):
  `ble_scan.py` lists nearby devices, `ble_record.py` records frames, and `analyze.py` shows
  which bytes change over a recording.

## Limitations

- **Read-only:** the app can't switch the AC or USB outputs on or off.
- **Solar input:** with no solar panel connected it reads 0 W. Which of the two input values
  includes solar is unconfirmed, so a connected panel may show under AC.
- **One connection:** while Power Meter is connected, the Android app can't connect, and vice versa.
- **No monitoring while the computer sleeps:** alerts arrive only while the Mac or PC is awake.
- **Battery capacity:** the 1000 Wh default comes from the model name and hasn't been measured.
  Adjust it in Settings if the time-left estimate looks off.

## Contributing

If your station shows a reading the app doesn't decode, or a value that looks wrong:

1. Click **Record Raw Frames**.
2. Change one thing, for example plug in a load or connect a solar panel, and note the time.
3. Click **Stop Recording**.
4. Open an issue with the file from `~/Library/Logs/PowerMeter/` (Mac) or
   `%LOCALAPPDATA%\PowerMeter\Logs` (Windows) and what you changed.

The recording holds only the station's readings.

## License

The code is released under the [MIT License](LICENSE).

The license doesn't cover the Growatt name or logo (`Resources/growatt-logo.png` and the app icon
that uses it). Growatt and the Growatt logo are trademarks of their owner. They are used here only
to name the device this app works with.
