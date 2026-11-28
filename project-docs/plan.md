# PowerMeter — macOS menu-bar monitor for the INFINITY 1000 power station

Status: **BUILT, running live** (2026-11-28). Approved without a Codex review (plan or code).
Done: all readings the Android app shows are mapped (AC input and USB from the 12:56 recording).
Notifications allowed and a test alert shown (13:1x). App icon added; single installed copy.
Open: solar input order unconfirmed (no panel); AC/USB switch state.

## 1. Goal

A native macOS app that connects to the power station over Bluetooth LE and shows its live
readings in the menu bar, replacing the Android app for day-to-day monitoring, and notifies
when a power outage starts or ends and when the battery runs low.

## 2. Decisions already made

| Decision | Choice | Why |
|---|---|---|
| Language | **Swift 6 + SwiftUI + CoreBluetooth** (exception to the global "TypeScript only" rule) | A TypeScript app would need Electron plus a native BLE addon, and Node isn't installed. Swift 6.4 from the Command Line Tools builds and tests without Xcode (smoke-tested 2026-11-28). |
| Scope v1 | **Read-only** — no output on/off buttons | Writing commands needs the Android app's write traffic captured first (v2). |
| Outputs | AC **and USB** output watts | User request. |
| Location | `~/src/learn/power_meter` | User choice. |
| Secrets | None — no `.env` / `.env.example` needed | Nothing to configure but a capacity number. |

## 3. What we know about the device (decoded 2026-11-28)

- BLE name `YIchu:98A3164B29D0` (the Android app calls it "INFINITY 1000 29D0"). No pairing.
- Service `0xABF0`, characteristic `0xABF1` (read/notify/write/indicate). After subscribing,
  the device pushes 4 frames about once a second; no request needed.
- **One central at a time**: while the Mac is connected, the Android app cannot connect, and the
  device stops advertising while either is connected.

**Frame format** (validated on 812 recorded frames, 0 failures):

```
"W" "L" | 00 10 | type (1) | length (2, BE) | payload (length) | CRC-16/MODBUS (2, LE)
```
The CRC covers every byte from `W` to the end of the payload. Bytes 2–3 (`00 10`) are constant,
meaning unknown; they are not validated.

**Fields** (payload offsets, big-endian):

| Frame | Field | Encoding | Confidence |
|---|---|---|---|
| 0x53 | Battery % | `p[0]` u8 | ✅ matches Android app |
| 0x53 | Battery temperature | `p[30..31]` i16 × 0.1 °C | ✅ matches Android app |
| 0x53 | Battery current | `p[6..9]` i32 × 0.01 A, negative = discharging | ✅ strong (V×I ≈ output ÷ 0.92) |
| 0x53 | Battery voltage | `p[51..52]` u16 × 0.01 V | ✅ strong |
| 0x51 | Output total | TLV tag `0xAA`: `v[8..9]` u16 W | ✅ rose 92 → 114 W with a phone on USB; MacBook charger step 93 → 165 W matches its power log to the second |
| 0x51 | AC output | `0xAA` `v[10..11]` u16 W | ✅ stayed 92 W while the phone charged |
| 0x51 | USB output | `0xAA` `v[20..21]` u16 W; the app uses total − AC (same value every frame, right for any port) | ✅ 0 → 22 W → 0 with the phone |
| 0x51 | AC input | `0xAA` `v[0..1]` and `v[2..3]` u16 W, equal without solar | ✅ 0 W in the outage, 437–445 W on grid; the charger's 441 W = battery 305 W + output 92 W at ~90 % |
| 0x51 | Input total vs AC | `v[0..1]` taken as total, `v[2..3]` as AC (by analogy with the output pair); solar = total − AC | ⚠ order unconfirmed until a solar panel is connected |
| 0x51 | Tag `0xAB` (26 B) | all zero in every recording | ❓ unused so far |
| 0x51 | Other temperatures | TLV tag `0xAC` (10 B): `v[0..1]` = battery temp copy, 4 more × 0.1 °C | ⚠ unlabelled, not shown |
| 0x50 | `p[3]` | 0x2A on battery, 0x3B on grid (bits 0 and 4 set) | ❓ status bits, maybe grid present / charging |
| 0x52 | `p[18]` | 1 on battery, 0 on grid | ❓ maybe "inverter on battery" |
| 0x51 | Tag `0xBA` `v[0]` | 20 on battery, 99–100 while charging | ❓ unknown |

Frame 0x51 is tag-length-value: parse **by tag**, never by fixed offset, so an extra or
reordered block from a firmware change doesn't shift every field.

**Still unknown**: the AC/USB switch state (needs a switch toggled while recording, which would cut
the loads on AC) and which input value is solar-inclusive. The built-in raw-frame recorder (§5.6)
captures what's needed when that happens.

## 4. Architecture

Swift package, two targets plus tests — device logic is pure Swift and fully testable without
Bluetooth:

```
power_meter/
├── Package.swift
├── Sources/
│   ├── PowerMeterCore/            # pure Swift, no CoreBluetooth/SwiftUI
│   │   ├── CRC16.swift            # CRC-16/MODBUS
│   │   ├── FrameStream.swift      # byte buffer → validated frames (resync on "WL")
│   │   ├── Frame.swift            # Frame { type, payload }
│   │   ├── TLV.swift              # tag-length-value parser for 0x51
│   │   ├── TelemetryDecoder.swift # frames → Telemetry (merges 0x51 + 0x53)
│   │   ├── Telemetry.swift        # struct of optional readings + timestamp
│   │   ├── PowerState.swift       # onGrid / onBattery / charging, with debounce
│   │   ├── AlertPolicy.swift      # outage + low-battery rules, hysteresis
│   │   └── RuntimeEstimator.swift # time remaining from % × capacity ÷ battery W
│   └── PowerMeter/                # the app
│       ├── Entry.swift            # @main: app, or `--headless` live printout
│       ├── PowerMeterApp.swift    # MenuBarExtra (.window style), LaunchAtLogin
│       ├── BLEClient.swift        # CoreBluetooth central: scan, connect, notify, reconnect
│       ├── TelemetryStore.swift   # @MainActor @Observable: latest Telemetry, connection state
│       ├── Notifier.swift         # UNUserNotificationCenter
│       ├── FrameRecorder.swift    # raw TSV capture to ~/Library/Logs/PowerMeter/
│       └── Views/                 # MenuBarLabel, Panel, Readings, Settings, PanelState (no @State: §8)
├── Tests/PowerMeterCoreTests/     # Swift Testing (+ Fixtures/*.tsv recorded today)
├── Resources/Info.plist           # LSUIElement, NSBluetoothAlwaysUsageDescription, bundle id, icon
├── Resources/AppIcon.icns         # drawn by scripts/make-icon.swift
├── Resources/growatt-logo.png     # brand logo used in the icon (from the user)
├── scripts/
│   ├── build-app.sh               # swift build -c release → PowerMeter.app, ad-hoc codesign
│   ├── install.sh                 # move to ~/Applications (one copy only)
│   ├── make-dmg.sh                # release DMG: app + Applications shortcut
│   ├── make-icon.swift            # draws the app icon → Resources/AppIcon.icns
│   ├── test.sh                    # test gate: swift test with the Testing plugin path
│   └── protocol/                  # today's Python capture/analyse tools, moved out of /tmp
├── project-docs/plan.md
├── CLAUDE.md
└── .gitignore                     # .build/, *.app, .DS_Store, .env*
```

Every file stays under 300 lines and every function under 50 (global quality gate).

## 5. Behaviour

### 5.1 Connection
- First run: scan (no service filter, since the device advertises `0x1811`, not `0xABF0`) and
  match name prefix `YIchu`; remember the peripheral identifier in `UserDefaults`.
- Later runs: `retrievePeripherals(withIdentifiers:)` then `connect`. A CoreBluetooth connect
  request never times out, so the app reconnects by itself whenever the device becomes free
  (e.g. after the Android app disconnects).
- On disconnect: log the reason, set state, re-issue `connect`.
- **"Release for Android app"** button: disconnects and pauses reconnecting until pressed again,
  because the device only accepts one connection.
- App Nap: hold a `ProcessInfo.beginActivity` assertion while connected so readings and
  outage alerts aren't throttled when the panel is closed.

### 5.2 Decoding
- `FrameStream` appends each notification to a buffer, finds `WL`, waits for the full
  `7 + length + 2` bytes, checks the CRC; on a bad frame it drops one byte and resyncs. It handles
  frames split across notifications and several frames in one notification.
- Bad frames are counted and logged (`os.Logger`, category `decode`) once a minute when the count
  is non-zero. Never silently dropped.

### 5.3 Power state (outage detection without knowing the AC-input field yet)
- **With AC input known** (normal case): AC input ≥ 5 W → on grid (charging if current ≥ +0.30 A),
  so a heavy load discharging the battery on grid is *not* an outage. AC input < 5 W and current
  ≤ −0.30 A → on battery. AC input < 5 W and not discharging is ambiguous (full and idle on grid
  also reads 0 W) and keeps the current state.
- **Without AC input** (first second after connecting): current ≤ −0.30 A → on battery,
  ≥ −0.10 A → grid, ≥ +0.30 A → charging; the band in between keeps the current state.
- Every change must hold for 15 s before it is accepted.

### 5.4 Notifications
- "Power outage — running on battery (95%, ~9 h left)" on entering *On battery*, including at
  launch if already on battery.
- "Power restored" on leaving *On battery*.
- "Battery at 20%" / "Battery at 10%" on crossing downward, each once; re-armed at ≥ threshold + 5%.
- Each type can be switched off in Settings. A lost connection is shown in the UI only, never as
  a notification (too noisy).

### 5.5 UI
- **Menu bar label**: battery SF Symbol by level + `95% · 94 W`; `bolt.fill` when charging;
  `bolt.slash` and `—` when disconnected; a red dot when on battery.
- **Panel** (~320 pt):
  - header: device name + connection dot
  - big battery %, status line ("On battery · ~9 h 20 m left" / "Charging" / "On grid")
  - Input (AC, PV, total) | Output (AC, USB, total)
  - Battery: voltage, current, temperature
  - footer: "Updated 1 s ago", Release-for-Android toggle, Record-raw-frames toggle, Settings, Quit
- **Settings**: capacity (Wh, default **1000**, from the model name), notification toggles,
  launch at login (`SMAppService.mainApp`).

### 5.6 Raw-frame recorder
A toggle that writes `epoch<TAB>hex` per frame to `~/Library/Logs/PowerMeter/frames-<stamp>.tsv`,
the same format as today's captures, so `scripts/protocol/analyze.py` works on it. It's for
mapping AC input / PV input when the grid returns, and for v2 work.

### 5.7 Runtime estimate
`remaining h = (battery % / 100 × capacity Wh) ÷ (voltage × |current|)`, with battery power
averaged over the last 60 s; shown only while discharging. Capacity is a setting until it is
verified (§8).

## 6. Steps

0. **USB capture (needs you)**: record 60 s while a phone charges from a USB port. Maps USB
   output watts, and which `0xAA` value is total vs AC. Save it as a test fixture.
1. **Scaffold**: package, targets, `.gitignore`, `CLAUDE.md`, `git init` (no commits unless you
   ask); move the Python tools into `scripts/protocol/`; copy fixtures.
2. **Core + tests** (test-first): CRC16, FrameStream, TLV, TelemetryDecoder, PowerState,
   AlertPolicy, RuntimeEstimator.
3. **BLEClient** + TelemetryStore, logged; a `--headless` debug flag prints decoded telemetry to
   stdout for live checks without the UI.
4. **UI**: menu-bar label, panel, settings.
5. **Notifier** + FrameRecorder + launch at login.
6. **Packaging**: `build-app.sh` (Info.plist, ad-hoc `codesign`), `install.sh`.
7. **Live verification** against the device and the Android app (§7).

## 7. Tests and success criteria

**Unit tests (Swift Testing, `swift test`)**, all against frames recorded today:
- CRC: known frames pass; one flipped bit fails.
- FrameStream: valid frame; bad CRC rejected; wrong magic rejected; truncated frame waits for
  more bytes; length larger than the buffer waits; two frames in one chunk; one frame split over
  two chunks; garbage before `WL` skipped and the following frame still parsed.
- TLV: known blocks parsed; unknown tag skipped; length overrunning the payload rejected, no crash.
- Decoder: fixture frame → battery 97 %, temperature 31.x °C, voltage 33.16 V, current −3.03 A,
  output 93–94 W.
- **Replay of `recording-3.tsv`** (MacBook charger test): all 349 frames valid; output peaks at
  165 W for t ≈ 31–45 s and stays at 92–95 W outside it.
- PowerState: on-battery after 15 s at −3 A, not after 10 s; a 5 s spike doesn't flap it; restore
  works.
- AlertPolicy: each alert fires once; 20 % and 10 % fire once going down; re-arm needs +5 %.
- RuntimeEstimator: 95 %, 1000 Wh, 100 W → 9.5 h; charging or zero current → no estimate.
- Settings boundary: capacity accepts 100–10 000 Wh; rejects 0, negative, 10 001, non-numeric.

**Done when**:
1. `scripts/test.sh`: 0 failures (count reported).
2. `swift build -c release`: no compiler warnings. The linker's "search path not found" warnings
   come from the Command Line Tools layout and are accepted.
3. `scripts/build-app.sh` produces `PowerMeter.app`; `codesign --verify` passes; the Info.plist
   has `LSUIElement` and `NSBluetoothAlwaysUsageDescription`.
4. Live: within 15 s of launch the menu bar shows the same battery % as the Android app, output
   within ±2 W, temperature within ±0.5 °C.
5. Live: plugging a USB load shows non-zero USB watts and total = AC + USB; plugging the MacBook
   charger shows the output step within 2 s.
6. Live: while on battery (as now), the outage notification appears within ~20 s of launch.
   "Power restored" is covered by unit tests now and checked live when the grid returns.
7. Live: switching the Mac's Bluetooth off and on → reconnected within 30 s; "Release for
   Android app" lets the Android app connect.

## 8. Risks and open questions

- **AC input / PV input / switch states unmapped**: shown as "—"; map from a raw recording once
  the grid returns.
- **Battery capacity** assumed 1000 Wh: check it against an hour of recorded % drop vs Wh drawn
  (V×I integrated).
- **Notifications (resolved)**: launches at 12:50–12:54 were refused; from 13:03 macOS granted them,
  and a rebuild didn't reset the grant. Settings → Notifications shows the live status and has a
  Send Test Alert button; the test banner appeared.
- **Bluetooth permission prompt** on first launch: click Allow once.
- **Mac asleep = no monitoring**: during an outage on battery the Mac may sleep; alerts arrive
  only while it is awake.
- **Toolchain (found while building)**: `@State` is an Xcode-only macro in this SDK, so view state
  lives in `@Observable` classes; bare `swift test` intermittently can't load the Swift Testing
  macro plugin, so `scripts/test.sh` passes its folder explicitly. Details in `CLAUDE.md`.
