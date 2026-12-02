# Handoff: Power Meter for Windows (WPF)

You are building the Windows version of **Power Meter**, a desktop app that shows the live
readings of a **Growatt INFINITY 1000** portable power station over Bluetooth Low Energy. A macOS
version already exists in this repository and works against the real device. Your job is to
match its behaviour exactly, as a **beautiful, modern WPF app**.

This file is self-contained: everything learned while building the macOS app is here. Where it
points to a file in the repo, that file is the source of truth.

**Before writing any code:** read this whole file, check the environment (§11 step 0), write
the plan to `project-docs/windows-plan.md`, ask the user the open questions in §12, and wait for
approval.

---

## 1. Goal and definition of done

A Windows 11 (also Windows 10 2004+) desktop app that:

- connects to the power station over BLE without pairing, and reconnects on its own;
- shows battery %, battery state, AC input, solar input, AC/USB/total output, battery voltage,
  current, power, temperature and estimated time left, in a polished window and a tray flyout;
- shows a live tray icon and tooltip (`95% · 94 W`);
- posts Windows toast notifications for power outage, power restored, and battery at 20% and 10%;
- records raw frames to a file for later protocol work;
- never writes to the device.

**Done** means:
- `dotnet test` reports 0 failures, with every test in §9 ported;
- `dotnet build -c Release` reports 0 warnings;
- the app runs live against the station, and its readings match the Android app or the macOS
  app (§10);
- the user has approved the look.

## 2. Ground rules

- **Read-only.** Never write to characteristic `0xABF1` or any other characteristic. Turning
  outputs on or off is out of scope; it would need the Android app's write traffic captured
  first.
- **One connection at a time.** The station accepts a single BLE central. While the Mac app, the
  Android app or your app is connected, the station stops advertising and the others can't
  connect. To test, quit the macOS app, or click **Release for Android App** in it.
- **Same numbers as macOS.** Port the logic and its tests from `Sources/PowerMeterCore`. Don't
  re-derive the protocol or invent thresholds. If something here looks wrong against the device,
  stop and tell the user. Don't silently change it.
- **Plan first, one step at a time.** Show the plan, get approval, then build in the order of
  §11, reporting after each milestone.
- Follow the `CLAUDE.md` files on this machine (global and repo) as well as this file.

## 3. Reference material in this repo

| Path | What it is |
|---|---|
| `project-docs/plan.md` §3 and §5 | Decoded protocol with evidence; behaviour rules (power state, alerts, UI) |
| `Sources/PowerMeterCore/*.swift` | Reference implementation to port: `CRC16`, `FrameStream`, `TLV`, `Frame`, `Telemetry` (decoder), `PowerState`, `AlertPolicy`, `RuntimeEstimator`, `Settings` (capacity validation + formatting) |
| `Tests/PowerMeterCoreTests/*.swift` | 56 tests to port (§9) |
| `Tests/PowerMeterCoreTests/Fixtures/*.tsv` | Three real recordings from the device, used by the replay tests. Copy them; don't edit them |
| `Sources/PowerMeter/*.swift` | macOS app: BLE client, store, notifier, recorder, SwiftUI views. Use for behaviour and wording, not structure |
| `docs/icon.png` (256 px), `Resources/growatt-logo.png` | App icon art and the Growatt logo. Build the Windows `.ico` from `docs/icon.png` |
| `docs/screenshot.png` | The macOS panel, for content parity |
| `scripts/protocol/*.py` | Python + `bleak` tools: `ble_scan.py`, `ble_record.py`, `analyze.py`. They run on Windows too (`pip install bleak`) |

## 4. The device protocol

### 4.1 Discovery and connection
- Advertised local name: `YIchu:98A3164B29D0`, so match on the prefix **`YIchu`**. The name may
  arrive only in the scan response, so use **active** scanning.
- It advertises service `0x1811`, **not** `0xABF0`. Don't filter the scan by service.
- GATT: service `0000abf0-0000-1000-8000-00805f9b34fb`, characteristic
  `0000abf1-0000-1000-8000-00805f9b34fb` (read/notify/write/indicate). Enable **notify** on
  `0xABF1`. The station then pushes 4 frames about once a second without being asked.
- No pairing. The station stops advertising while any central is connected.
- Display name: `YIchu:98A3164B29D0` → `INFINITY 1000 29D0`, the last 4 characters, as the
  Android app shows it.

### 4.2 Frame format
```
"W" "L" | 00 10 | type (1) | length (2, big-endian) | payload (length) | CRC (2, little-endian)
```
- CRC-16/MODBUS (poly 0xA001 reflected, init 0xFFFF) over every byte from `W` to the end of the
  payload. Its check value for ASCII `123456789` is `0x4B37`.
- Bytes 2–3 (`00 10`) are constant but not validated.
- The largest payload seen is 73 bytes. Treat a length over **256** as corrupt.
- Notifications may split or merge frames. Buffer the bytes, and on a bad frame drop one byte
  and resync on the next `WL`.

### 4.3 Frame types and fields (payload offsets; multi-byte values big-endian)

| Type | Size | Field | Encoding |
|---|---|---|---|
| `0x53` battery | 53 B | Battery % | `p[0]` u8; above 100 is malformed |
| | | Battery current | `p[6..9]` i32 × 0.01 A; negative = discharging |
| | | Battery temperature | `p[30..31]` i16 × 0.1 °C |
| | | Battery voltage | `p[51..52]` u16 × 0.01 V |
| `0x51` power | 73 B | List of tag-length-value blocks: `tag (1) \| len (1) \| value`. Parse **by tag**, never by fixed offset | |
| | | Tag `0xAA` (24 B) `v[0..1]` | Input total W (u16) |
| | | `0xAA` `v[2..3]` | AC input W |
| | | `0xAA` `v[8..9]` | Output total W |
| | | `0xAA` `v[10..11]` | AC output W |
| | | `0xAA` `v[20..21]` | USB output W. The app computes **USB = output total − AC output** (always equal in recordings, and right for any USB port) |
| | | Solar | **input total − AC input**, floored at 0. Which input value includes solar is unconfirmed (no panel); keep that assumption isolated |
| | | Tag `0xAB` (26 B) | Always zero so far; ignore |
| | | Tag `0xAC` (10 B) | Internal temperatures × 0.1 °C (`v[0..1]` = battery temperature copy); not shown |
| | | Tag `0xBA` (5 B) | Unknown; `v[0]` 20 on battery, 99–100 while charging |
| `0x50` status | 4 B | `p[3]` | `0x2A` on battery, `0x3B` on grid; unknown meaning, ignored |
| `0x52` flags | 36 B | `p[18]` | 1 on battery, 0 on grid; unknown meaning, ignored |

Battery power = voltage × current (negative while discharging).

### 4.4 Test vectors: real frames, hex
```
status  574c00105000040000002afe6c
          → type 0x50, payload 0000002a, ignored by the decoder
flags   574c001052002400000000000000000000000000000000000000010000000000000000000000000000000072fd
          → type 0x52, ignored
battery 574c0010530035626400000019fffffea200000000000000000000000000000000000000010143000000000000000000000000000000000000010cf27210
          → 98 %, −3.50 A, 32.3 °C, 33.14 V, battery power −115.99 W
power   574c0010510049aa180000000000000000006b006b000000000000000000000000ab1a0000000000000000000000000000000000000000000000000000ac0a0143018102260226019aba05140000015e17bb
          → output total 107 W, AC 107 W, USB 0, input total 0, AC input 0, solar 0
          → TLV blocks: 0xAA 24 B, 0xAB 26 B, 0xAC 10 B, 0xBA 5 B
```

### 4.5 Recording format (keep it identical)
One line per BLE notification: `epoch-seconds with 3 decimals<TAB>lowercase hex\n`, for example
`1764324013.032\t574c0010...`. The fixtures use it, `scripts/protocol/analyze.py` reads it, and
the Windows recorder must write it, to `%LOCALAPPDATA%\PowerMeter\Logs\frames-yyyyMMdd-HHmmss.tsv`.
Write and parse numbers with `CultureInfo.InvariantCulture`. The user's Windows locale may not
use `.` as the decimal separator, or may use Persian digits.

## 5. Behaviour rules (port exactly; see `Sources/PowerMeterCore`)

### 5.1 Power state (`PowerState.swift`)
States: `Unknown`, `Grid`, `Battery`, `Charging`. They're evaluated on each battery frame, using
the latest AC input.
- **AC input known** (normal):
  - AC input ≥ **5 W** → `Charging` if current ≥ **+0.30 A**, else `Grid`. A heavy load
    discharging the battery while on grid is *not* an outage.
  - AC input < 5 W and current ≤ **−0.30 A** → `Battery`.
  - AC input < 5 W and not discharging → ambiguous, keep the current state (full and idle on grid
    also reads 0 W).
- **AC input unknown** (first second after connecting):
  - current ≤ −0.30 A → `Battery`; ≥ +0.30 A → `Charging`; ≥ −0.10 A → `Grid`;
  - between −0.30 and −0.10 A → keep the current state.
- **Debounce:** a new state must be the candidate continuously for **15 s** before it's accepted.
  The pending candidate resets whenever the reading is ambiguous or matches the current state.
- On disconnect, reset to `Unknown`.

### 5.2 Alerts (`AlertPolicy.swift`)
- **Outage started:** on entering `Battery` from any other known state, including the first known
  state after launch (so an outage already under way is announced).
- **Power restored:** on leaving `Battery` for `Grid` or `Charging`.
- `Unknown` is ignored and doesn't update the last known state, so a dropped connection doesn't
  repeat an alert.
- **Low battery:** thresholds 20% and 10%. Each fires once going down, and only while in
  `Battery`. If both are crossed at once, fire only the lowest. A threshold re-arms when the
  battery reaches threshold + 5% (any state).
- Separate settings switch outage/restored alerts and low-battery alerts on or off.

### 5.3 Time left (`RuntimeEstimator.swift`)
- Discharge power = −(voltage × current), averaged over the last **60 s** of samples.
- Hours = battery% / 100 × capacity Wh ÷ average discharge W. There's no estimate below
  **1 W**, and none unless the state is `Battery`.
- Capacity setting: default **1000 Wh**. It's valid only as a finite number from **100** to
  **10 000**, after trimming spaces. Reject `1000Wh`, `inf`, `nan` and empty input. Errors:
  - "Enter the capacity as a number of watt-hours."
  - "Capacity must be between 100 and 10,000 Wh."

  Show the error inline, under the field, on Save or Enter.

### 5.4 Display strings
- Missing value: `—`.
- Watts `94 W`; percent `95%`; voltage `33.14 V` (2 dp); current `-3.03 A` (2 dp); power `305 W`
  (0 dp); temperature `31.3 °C` (1 dp).
- Duration: `9 h 30 m`, `45 m` under an hour, `0 m` for negative values.
- Battery status line: `On Battery · 9 h 30 m left` (or `On Battery` with no estimate),
  `On Grid`, `Charging`, `Checking…` (connected, state unknown); when not connected, show the
  connection label.
- Connection labels: `Starting`, `Bluetooth is off`, `Bluetooth not allowed`, `Searching`,
  `Waiting for device`, `Connected`, `Released for Android app`.
- Notifications:
  - "Power Outage" / "Running on battery at 95%, about 9 h 30 m left." (drop the time part when
    there's no estimate)
  - "Power Restored" / "The power station is back on grid power."
  - "Battery at 20%" / "Reduce the load or plug the power station in, about 2 h 10 m left."
  - Test: "Test Alert" / "Power Meter notifications are working."
- Labels use Title Case ("Release for Android App", "Record Raw Frames", "Send Test Alert").
  Sentences stay sentence case.

## 6. Windows stack and architecture

**Recommended stack.** Verify current versions and package names on NuGet before adding them;
these were current as of late 2026.
- **.NET 10 (LTS)**, C#, WPF. App project TFM `net10.0-windows10.0.19041.0`, so the WinRT
  Bluetooth and notification APIs are available. Core library: plain `net10.0`.
- **WPF-UI** (lepoco/wpfui, NuGet `WPF-UI`): Fluent / Windows 11 controls, `FluentWindow` with
  Mica, system dark/light theme, accent colour. This does most of the "beautiful".
- **CommunityToolkit.Mvvm**: `ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`.
- **H.NotifyIcon.Wpf**: tray icon, tooltip, context menu, flyout. WPF has none built in.
- **LiveChartsCore.SkiaSharpView.WPF** (LiveCharts2): the live history chart.
- **Toast notifications:** `Microsoft.Toolkit.Uwp.Notifications` (`ToastContentBuilder`) works
  for unpackaged desktop apps. Check whether a newer CommunityToolkit package has replaced it.
- **Tests:** xUnit (+ FluentAssertions if wanted).

**Solution layout.** Suggested location: `windows/` in this repo (confirm with the user, §12).
```
windows/
  PowerMeter.sln
  src/PowerMeter.Core/        # net10.0, no Windows APIs: Crc16Modbus, FrameStream, Tlv, Frame,
                              # Telemetry + TelemetryDecoder, PowerStateMachine, AlertPolicy,
                              # RuntimeEstimator, CapacitySetting, Format
  src/PowerMeter.App/         # WPF: BleClient (ITelemetrySource), ReplaySource, TelemetryStore
                              # (view model), Notifier, FrameRecorder, TrayService, Settings,
                              # Views/, Assets/ (AppIcon.ico, growatt-logo.png)
  tests/PowerMeter.Core.Tests/  # xUnit; Fixtures/ copied from Tests/PowerMeterCoreTests/Fixtures
```
- **One data source interface**, `ITelemetrySource`, raising byte chunks and connection-state
  changes:
  - `BleClient` implements it for the real device.
  - `ReplaySource` implements it by replaying a fixture `.tsv` at recorded speed (loop optional).
  - `PowerMeter.exe --replay path\to\file.tsv` runs the whole UI from a recording, so the UI can
    be built and demoed without the station.
- BLE and timer callbacks arrive on background threads. Marshal to the `Dispatcher` before
  touching view-model state.
- Settings: JSON in `%APPDATA%\PowerMeter\settings.json`. Fields: capacity, alert switches,
  launch at login, start minimised, theme, remembered device address.
- Launch at login: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, pointing at the exe
  with `--minimized`.
- Log errors with context (`Microsoft.Extensions.Logging` to a rolling file in
  `%LOCALAPPDATA%\PowerMeter\Logs`). Never swallow exceptions. Log bad frames at most once a
  minute, with counts.
- Single instance (named mutex). A second launch brings the first window forward.

## 7. BLE on Windows: implementation notes

- **Scanning:** `BluetoothLEAdvertisementWatcher` with
  `ScanningMode = BluetoothLEScanningMode.Active`; match `Advertisement.LocalName` starting with
  `YIchu`. Store `BluetoothAddress` (on Windows you get the real address). Later launches can go
  straight to the stored address, falling back to scanning.
- **Connecting:** `BluetoothLEDevice.FromBluetoothAddressAsync(addr)` →
  `GetGattServicesForUuidAsync(serviceUuid, BluetoothCacheMode.Uncached)` →
  `GetCharacteristicsForUuidAsync(charUuid, Uncached)` →
  `WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify)`.
  This writes the CCCD descriptor, the standard way to subscribe; it is not a write to `0xABF1`.
  Check every `GattCommunicationStatus` and log the failures.
- **Keep the link up:** create a `GattSession` from the device ID and set
  `MaintainConnection = true`.
- **Hold strong references** to the `BluetoothLEDevice`, the `GattDeviceService` and the
  `GattCharacteristic` in fields. If they're garbage-collected, `ValueChanged` silently stops
  firing (a well-known WinRT trap).
- **Reconnect:** watch `ConnectionStatusChanged`. On disconnect, go to `Waiting for device`,
  restart the advertisement watcher, and reconnect when the station advertises again. Use
  backoff on GATT failures (5 s doubling to 60 s). `Unreachable` usually means another central
  holds the station.
- **Release for Android App:** stop the watcher, unsubscribe (write `None` to the CCCD), dispose
  the session, characteristic, service and device, set `Released`, and don't reconnect until the
  user clicks **Reconnect**. Windows keeps the link alive while any reference remains.
- **Radio state:** `BluetoothAdapter.GetDefaultAsync()` and `Radio.StateChanged` drive
  `Bluetooth is off`. If the adapter has no LE support, say so in the UI.

## 8. UI design: make it beautiful

**Direction:** native Windows 11 Fluent, dark by default (follows the system theme), Mica
backdrop, rounded cards, calm motion. The Growatt green is the accent.

**Palette**
| Use | Colour |
|---|---|
| Accent / healthy / charging | Growatt green `#7EC137` (measured from the logo) |
| Gauge sweep end, warnings (≤ 20%) | Amber `#FFC542` |
| Critical (≤ 10%), disconnected | Red `#E5484D` |
| Text and surfaces | WPF-UI theme resources (don't hard-code greys) |

**Typography:** Segoe UI Variable. Numbers use tabular figures
(`Typography.NumeralAlignment="Tabular"`) so values don't jitter.

**Main window** (about 960×640, min 780×580, `FluentWindow`, Mica):
1. **Title bar:** app icon, "Power Meter", the device name (`INFINITY 1000 29D0`), and on the
   right a connection pill (green dot + `Connected`, amber `Waiting for device`, red
   `Bluetooth is off`).
2. **Hero row**
   - Left: a **battery ring gauge**, echoing the app icon. It's a 250° arc opening at the bottom,
     green → amber gradient, soft glow, percentage large in the centre (≈56 pt semibold), the
     status line under it (`On Battery · 9 h 30 m left`). The arc animates smoothly to new
     values; it turns amber ≤ 20% and red ≤ 10%.
   - Right: a **power-flow diagram**, Grid (AC in) and Solar on the left → Battery in the middle
     → AC out and USB out on the right, with watts on each node. Active paths show dots or dashes
     flowing in the direction of power, faster for more watts; idle paths are dim. When on
     battery, the Grid node shows `—` and a subtle "outage" badge. This is the screen people
     will look at most, so make it lovely.
3. **Cards row:** Input (AC, Solar, Total), Output (AC, USB, Total), Battery (Voltage, Current,
   Power, Temperature), each as label/value rows in a card.
4. **History card:** a LiveCharts2 chart of the last 30 minutes, held in memory. Input W and
   output W as smooth lines with soft gradient fills, battery % on a secondary axis. A legend
   and tooltips on hover.
5. **Footer:** `Updated 1 s ago` (ticks every second); buttons **Release for Android App** /
   **Reconnect**, **Record Raw Frames** / **Stop Recording** (shows the file name while
   recording), **Settings**.

**Settings** (WPF-UI navigation page or dialog):
- Battery Capacity (Wh), with Save and the inline validation from §5.3.
- Outage Alerts and Low Battery Alerts switches.
- Notification status, **Send Test Alert**, and a link that opens Windows notification settings
  (`ms-settings:notifications`).
- Launch at Login, Start Minimised, Theme (System / Dark / Light).

**Tray**
- **Live icon:** draw a small battery glyph filled to the level, green / amber / red by level, a
  bolt overlay when charging, a slash when disconnected. Regenerate it on change, and make it
  crisp at 16, 20, 24 and 32 px for DPI scaling.
- **Tooltip:** `95% · 94 W · On Battery`.
- **Left-click:** a compact flyout (about 360 px wide, Mica, anchored above the tray, closes when
  it loses focus) with the macOS panel's content: battery % and status, Input/Output, Battery,
  and Release/Record buttons. See `docs/screenshot.png`.
- **Right-click menu:** Open Power Meter, Release for Android App / Reconnect, Record Raw Frames,
  Settings, Quit.
- Closing the main window hides it to the tray; **Quit** exits.

**Polish checklist:** Per-Monitor V2 DPI awareness (`app.manifest`); keyboard access and
automation names on every control; animations respect the Windows "Animation effects" setting
(`SystemParameters.ClientAreaAnimation`); no layout shift when values change width; app icon
`.ico` with 16/24/32/48/64/256 px built from `docs/icon.png`.

## 9. Tests to port (xUnit, `PowerMeter.Core.Tests`)

Port every test in `Tests/PowerMeterCoreTests` with the same expectations. Summary:
- **CRC:** check value `0x4B37`; all four §4.4 frames verify; flipping one bit at offsets 0, 7,
  30 and the last byte changes the CRC.
- **FrameStream:** valid frame parsed; bad CRC rejected (`RejectedFrames` = 1); wrong magic
  skipped (`SkippedBytes` > 0); a truncated frame waits for the rest; header only waits; two
  frames in one chunk; one frame split across chunks; garbage `00 'W' 13` before a frame skipped
  (3 bytes) and the frame parsed; an impossible length (`FF FF`) rejected, then resynced.
- **TLV:** the power frame gives blocks `{AA:24, AB:26, AC:10, BA:5}`; an overrun returns null; a
  dangling tag returns null; empty input gives an empty result.
- **Decoder:** the battery and power frames decode to the §4.4 values; 0x50/0x52 are ignored; a
  2-byte battery frame is malformed (`battery frame has 2 bytes, expected 53`); battery % 101 is
  malformed; a power frame with no `0xAA` block is malformed.
- **Replays of the fixtures:**
  - `steady-93w.tsv` (on battery): 463 frames, 0 rejected; output 90–96 W throughout; battery %
    starts at 97, ends at 96, never rises; the state machine reaches `Battery` at t = 15–17 s.
  - `macbook-charger-step.tsv`: 349 frames; output peaks at exactly 165 W within t = 30–47 s and
    stays at 90–96 W for t < 29 or t > 48.
  - `grid-charging-usb-phone.tsv` (grid, charging, phone on USB): 405 frames; AC input 437–445 W
    and equal to input total, solar 0; output total = AC + USB in every frame; USB 20–23 W for
    t = 45–78 s and 0 for t < 41 or t > 81; derived USB equals `0xAA v[20..21]` in every power
    frame (> 90 checked); the final state is `Charging`.
- **Power state:** `Battery` after 15 s at −3 A but not after 10 s; a 5 s spike doesn't leave
  `Grid`; back to `Grid` at −0.05 A; `Charging` at +2.5 A; the hysteresis band keeps `Battery`;
  reset gives `Unknown`. With AC input: 441 W at −2 A stays `Grid`; 441 W at +9.07 A is
  `Charging`; 0 W at −3 A goes `Battery`; 0 W and 0 A keeps the current state.
- **Alerts:** outage once, then restored once; an outage under way at launch is announced; a
  reconnect (Unknown in between) doesn't repeat it; 20% and 10% fire once each going down; a drop
  from 50% to 8% fires only the 10% alert; re-arm needs +5%; no low-battery alert while charging.
- **Time left:** 95%, 1000 Wh, 100 W → 9.5 h; no estimate at 0, 0.5 or −50 W; the 60 s window
  drops old samples; no samples → no estimate.
- **Capacity:** accepts `100`, `1000`, ` 2048 `, `10000`; out of range: `99`, `0`, `-1000`,
  `10001`; not a number: empty, `abc`, `1000Wh`, `inf`, `nan`. .NET parses `NaN` and `Infinity`,
  so check for finiteness.
- **Format:** `9 h 30 m`, `45 m`, `0 m` for negative; `—` for missing; `94 W`, `95%`,
  `31.26 → 31.3 °C`, `-3.034 → -3.03 A`.

Add UI-free view-model tests where they're cheap (status line text, tray tooltip, colour
thresholds) by driving `TelemetryStore` from `ReplaySource`.

## 10. Live verification (with the user)

1. The station isn't connected to anything else: Mac app quit or released, Android app closed.
2. The app finds and connects within about 15 s. The connection pill shows `Connected`.
3. Values match the Android app (or the macOS app, one at a time): battery % equal, temperature
   within 0.5 °C, watts within 2 W.
4. A load on AC (for example a laptop charger) moves AC output and total within 2 s. A phone on
   USB shows USB watts, with total = AC + USB.
5. Toggling Bluetooth off and on reconnects within 30 s. **Release for Android App** lets the
   Android app connect, and **Reconnect** takes the station back.
6. **Send Test Alert** shows a toast. An outage (unplug the station from the wall) gives
   "Power Outage" about 15 s later, and plugging back in gives "Power Restored".
7. **Record Raw Frames** writes a `.tsv` that `python scripts/protocol/analyze.py <file>` reads
   with 0 bad frames.
8. `--replay Tests\PowerMeterCoreTests\Fixtures\grid-charging-usb-phone.tsv` drives the UI with
   the station off.

## 11. Steps

0. **Environment:** Windows version (`winver`; need 10.0.19041+); `dotnet --list-sdks`
   (install the .NET 10 SDK with `winget install Microsoft.DotNet.SDK.10` if missing); a
   Bluetooth adapter with LE (`Get-PnpDevice -Class Bluetooth`); `git` access to this repo.
1. **Plan:** `project-docs/windows-plan.md`, then the user's answers to §12, then approval.
2. **Core + tests:** solution skeleton, `PowerMeter.Core`, all §9 tests green. No UI yet.
3. **Data sources:** `ReplaySource` first, then `BleClient` with a minimal debug window that
   lists live values. Run the live checks in §10 items 2–3.
4. **Main window:** the full §8 design driven by replay, then by the device. Show the user
   screenshots, iterate on the look.
5. **Tray, flyout, toasts, settings, recorder, launch at login.**
6. **Packaging:** §12 decision. A self-contained `win-x64` publish
   (`dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`), plus an
   installer if chosen. Unsigned builds trigger SmartScreen ("More info → Run anyway"); say so
   in the release notes.
7. **Docs:** a Windows section in `README.md`, `windows/README.md` for building, release notes,
   and a GitHub release with the zip or installer next to the macOS DMG.

## 12. Ask the user before starting

1. **Location:** `windows/` in this repo (recommended; it shares fixtures and docs), or a new
   repository?
2. **Packaging:** a portable zip with a single `PowerMeter.exe`, or an installer (Inno Setup,
   or Velopack with auto-update from GitHub releases)?
3. **Scope check:** the history chart and the flow diagram are new compared with macOS. Keep
   both (recommended for the "beautiful" goal), or ship parity first?
4. **Windows machine facts** you can't detect: which Windows edition, and whether the laptop
   will sit next to the station (BLE range is a few metres through walls).
