# Plan: Power Meter for Windows (WPF)

Status: **ALL MILESTONES DONE** (2026-12-03) except publishing the GitHub release, which needs the
user (no `gh` on this machine). The app works end to end live against the station: window, tray,
toasts, launch at login, theme choice, `.ico`; the Velopack installer, update and uninstall are
verified on this machine. 114 tests green, 0 warnings. `windows/README.md` covers building and
releasing; the user-facing notes are `project-docs/release-notes/windows-v1.0.0.md`.
Follows `project-docs/windows-port-handoff.md`; that file and `project-docs/plan.md` §3/§5 stay the
source of truth for the protocol and behaviour.

## 1. Goal and definition of done

Unchanged from the handoff §1: a Windows 11 desktop app that connects to the INFINITY 1000 over
BLE without pairing, shows every reading the macOS app shows in a polished window and a tray
flyout, posts toasts for outage / restored / 20% / 10%, records raw frames, and never writes to
the device.

Done when:
1. `dotnet test` → 0 failures, every handoff §9 test ported.
2. `dotnet build -c Release` → 0 warnings.
3. Live against the station, readings matching the Android or macOS app (handoff §10).
4. The user has approved the look.

## 2. Environment check (handoff §11 step 0) — done 2026-12-02

| Check | Result |
|---|---|
| Windows version | **Windows 11 Pro, 26H2, build 26300.9974** ✅ (need ≥ 10.0.19041) |
| .NET SDK | **was absent** — no `dotnet` on the Windows PATH, nothing in `C:\Program Files\dotnet`, no Visual Studio, no MSBuild (`vswhere` returns nothing; `C:\Program Files\Microsoft Visual Studio\18\` is an empty leftover). **Now installed**: SDK **10.0.404** user-scoped at `%LOCALAPPDATA%\Microsoft\dotnet`, sha512 verified against the official release metadata, carrying runtimes `Microsoft.NETCore.App` / `Microsoft.AspNetCore.App` / **`Microsoft.WindowsDesktop.App` 10.0.15** plus the `Microsoft.WindowsDesktop.App.Ref` targeting pack, so WPF builds ✅ |
| .NET channel | Release metadata confirms channel 10.0: latest SDK **10.0.404**, support phase *active*, **EOL 2028-11-14**. `Microsoft.DotNet.SDK.11` = 11.0.100 exists but is STS; we stay on **10 (LTS)**, as the handoff recommends |
| Bluetooth LE | **Realtek Bluetooth Adapter** (USB VID_0489&PID_E123), status OK; *Microsoft Bluetooth LE Enumerator* present; WinRT `Windows.Devices.Radios.Radio` loads ✅ |
| The station itself | **already enumerated by Windows**: PnP device `YIchu:98A3164B29D0` at `BTHLE\DEV_98A3164B29D2`, with `BTHLEDEVICE\{0000ABF0-0000-1000-8000-00805F9B34FB}_98A3164B29D2` — the ABF0 service is visible to Windows, so the radio reaches it from where the machine sits ✅ |
| git access to the repo | ✅ the repo is this working tree, `/home/hamed/src/own/growatt_power_metrics` |
| Build over the UNC path | ✅ smoke-tested: `dotnet new wpf` + `dotnet add package WPF-UI 4.3.0` + `dotnet build -c Release` against `\\wsl.localhost\Ubuntu\...` → **0 warnings, 0 errors, 10 s** (cold NuGet restore 31 s). Windows reaches `api.nuget.org` in 1.1 s |
| Python for `scripts/protocol/` | `python.exe` is the Microsoft Store stub in `WindowsApps`; a real Python + `bleak` install is only needed if we re-capture protocol traffic (not needed for this port) |

**Two findings worth acting on.**

- **The BLE address is not the name suffix.** The advertised name ends `29D0`, the Bluetooth
  address is `98A3164B29D2` (two higher). So the display name must keep coming from the
  *advertised name* (`YIchu:98A3164B29D0` → `INFINITY 1000 29D0`, the Android app's name), never
  from the address. The macOS rule in `TelemetryStore.displayName` ports unchanged, and a stored
  address alone is not enough to show the right name — see §7.
- **This agent runs in WSL2 (Ubuntu 24.04), not on Windows.** WPF and the WinRT BLE APIs build
  and run only on the Windows side. The dev loop therefore goes through `powershell.exe`; see §10.

## 3. Decisions

| Decision | Choice | Why |
|---|---|---|
| Runtime | **.NET 10.0.404 (LTS)**, C# 14 | Handoff recommendation; verified available. .NET 11 is STS. |
| Core TFM | `net10.0` | Pure logic, no Windows APIs, so the port stays as testable as `PowerMeterCore`. |
| App TFM | `net10.0-windows10.0.19041.0` | Needed for WinRT Bluetooth + notifications; the machine is build 26300, far above it. |
| UI | **WPF + WPF-UI 4.3.0** (`FluentWindow`, Mica, system theme) | Verified: WPF-UI 4.3.0 ships a real `net10.0-windows7.0` asset. |
| MVVM | **CommunityToolkit.Mvvm 8.4.2** | `[ObservableProperty]` / `[RelayCommand]` source generators. |
| Tray | **H.NotifyIcon.Wpf 2.4.1** | Verified `net10.0-windows7.0` asset; WPF has no tray support. |
| Chart | **LiveChartsCore.SkiaSharpView.WPF 2.2.0** | Latest stable; ships `net8.0-windows10.0.19041`, which a `net10.0-windows10.0.19041.0` app consumes fine. |
| Toasts | **WinRT `ToastNotificationManager` directly, no package** (changed 2026-12-02) | The planned `Microsoft.Toolkit.Uwp.Notifications` is archived, and what it adds over the built-in API (a COM activator that relaunches a closed app on click) buys nothing here: the app is always running in the tray, so the in-process `Activated` event is enough. The app registers its own AUMID (`Growatt.PowerMeter`) under `HKCU\Software\Classes\AppUserModelId`, verified live: toasts show "Power Meter" with its icon. |
| Logging | **Microsoft.Extensions.Logging 10.0.15** + a small rolling-file provider | Matches the chosen runtime band (11.0.0 exists but is for .NET 11). Repo rule: log every error with context, swallow nothing. |
| Tests | **xunit.v3 4.0.3** + Microsoft.NET.Test.Sdk 18.12.0 + xunit.runner.visualstudio 4.0.1 | Current xUnit line, wired by hand (the SDK's `xunit` template still scaffolds v2) and run under plain `dotnet test` with no Visual Studio present. |
| Trimming | **off** | Not supported for WPF. `PublishSingleFile` is fine. |
| Location | **`windows/` in this repo** | User's choice: shares the fixtures, icon art and one release page. |
| Packaging | **Velopack 1.2.161** + the `vpk` 1.2.161 dotnet tool, auto-update from GitHub releases | User's choice. Verified: Velopack ships a native `net10.0` asset. See §11.1. |

## 4. Solution layout

`windows/` inside this repo (pending the user's answer, §13 Q1):

```
windows/
  PowerMeter.slnx                  # the .NET 10 SDK's XML solution format
  Directory.Build.props            # shared: nullable enable, warnings-as-errors, analyzers, version
  src/PowerMeter.Core/             # net10.0 — the port of Sources/PowerMeterCore
  src/PowerMeter.App/              # net10.0-windows10.0.19041.0 — WPF app
  tests/PowerMeter.Core.Tests/     # xunit.v3; fixtures linked from Tests/PowerMeterCoreTests/Fixtures
  README.md                        # how to build, test, run, publish
```

## 5. Port map

Pure logic, 1:1 with the Swift (`Sources/PowerMeterCore`, 441 lines total):

| Swift | C# | Notes |
|---|---|---|
| `CRC16.swift` | `Crc16Modbus.cs` | `static ushort Compute(ReadOnlySpan<byte>)` |
| `Frame.swift` | `Frame.cs`, `FrameType.cs`, `ByteReader.cs` | `Frame` needs hand-written structural equality (§6.1); `uint16BE/int16BE/int32BE` become span extensions |
| `FrameStream.swift` | `FrameStream.cs` | Same resync rules; `RejectedFrames`, `SkippedBytes` counters |
| `TLV.swift` | `Tlv.cs` | `IReadOnlyDictionary<byte, byte[]>?` — null on overrun |
| `Telemetry.swift` | `Telemetry.cs`, `TelemetryDecoder.cs` | `Telemetry` as a `record` for free structural equality; `DecodeOutcome` as a readonly struct with the exact malformed strings |
| `PowerState.swift` | `PowerStateMachine.cs`, `PowerSource.cs` | Thresholds and the 15 s debounce as named constants |
| `AlertPolicy.swift` | `AlertPolicy.cs`, `PowerAlert.cs` | `PowerAlert` as a record hierarchy (`OutageStarted`/`PowerRestored`/`LowBattery`) |
| `RuntimeEstimator.swift` | `RuntimeEstimator.cs` | 60 s window, 1 W floor |
| `Settings.swift` | `CapacitySetting.cs`, `Format.cs` | Error strings verbatim; see §6.2–6.4 |

App layer, taking behaviour and wording from `Sources/PowerMeter` but structured for WPF:

| macOS | Windows |
|---|---|
| `BLEClient.swift` | `Ble/BleClient.cs` implementing `ITelemetrySource` + `Ble/ConnectionState.cs` (the seven labels, verbatim) |
| — (new) | `Ble/ReplaySource.cs` — replays a fixture `.tsv` at recorded speed, so the UI builds and demos with the station off |
| `TelemetryStore.swift` | `ViewModels/TelemetryStore.cs` — same fold: bytes → frames → telemetry → power state → runtime → alerts, plus a 30-minute in-memory history ring for the chart |
| `Notifier.swift` | `Services/Notifier.cs` — `ToastContentBuilder`; same titles and bodies |
| `FrameRecorder.swift` | `Services/FrameRecorder.cs` — `%LOCALAPPDATA%\PowerMeter\Logs\frames-yyyyMMdd-HHmmss.tsv`, identical `epoch<TAB>hex` lines |
| `UserDefaults` | `Services/AppSettings.cs` — JSON at `%APPDATA%\PowerMeter\settings.json` |
| `LaunchAtLogin` (SMAppService) | `Services/LaunchAtLogin.cs` — `HKCU\...\Run` → `"<exe>" --minimized` |
| `PanelView` / `ReadingsViews` / `SettingsView` | `Views/MainWindow.xaml`, `Views/TrayFlyout.xaml`, `Views/SettingsPage.xaml`, `Controls/BatteryRing.cs`, `Controls/PowerFlowDiagram.cs` |
| `MenuBarLabel.swift` | `Services/TrayIconRenderer.cs` (live icon) + the tooltip string |

Repo rules hold: every file ≤ 300 lines, every method ≤ 50 lines.

**Toast facts found live (2026-12-02).** For an unpackaged app, `ToastNotifier.Setting` throws
`0x80070490` (not found) until the app has shown its first toast; Windows then creates its
`Notifications\Settings\Growatt.PowerMeter` entry and reports `Enabled`. The Settings status line treats
the not-found case as allowed, with a note, instead of an error.

## 6. Swift → C# traps to get right (the risky part of the port)

These are places where a literal translation silently changes a number. Each gets a test.

1. **`Frame` equality.** Swift's `Equatable` on `[UInt8]` compares elementwise; a C# `record` with a
   `byte[]` compares by reference. Implement `IEquatable<Frame>` over the payload span, or the
   FrameStream tests pass for the wrong reason.
2. **`Math.Round` is banker's rounding.** Swift's `.rounded()` is half-away-from-zero.
   `Format.Duration` must use `Math.Round(hours * 60, MidpointRounding.AwayFromZero)`.
3. **Number parsing is locale- and infinity-sensitive.** Swift's `Double("inf")` *succeeds*
   (hence the `isFinite` check, and the test that `inf`/`nan` are rejected). .NET's
   `double.TryParse` also accepts `Infinity`/`NaN`, and with its default `NumberStyles` would
   accept `1,000` as 1000 — which Swift rejects. So:
   `double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v)`.
   Extra cases to add on top of the §9 list: `1,000` and Persian digits `١٠٠٠` must both be
   "Enter the capacity as a number of watt-hours." (the user's Windows locale is not guaranteed
   to be en-US).
4. **Every format and parse is `CultureInfo.InvariantCulture`.** `"F2"`/`"F1"`/`"F0"` for the
   decimals, `"F3"` for the recorder's epoch seconds, and invariant parsing in the fixture loader
   and `ReplaySource`. A Persian or German locale must not turn `33.14 V` into `33,14 V` or break
   the recording format `analyze.py` reads.
5. **Fixture line endings.** The three `.tsv` files are LF today. If git ever checks them out CRLF
   on the Windows side, a naive split on `\n` leaves `\r` in the hex and every frame fails. The
   loader trims `\r`, and `.gitattributes` pins `*.tsv` to `eol=lf`.
6. **`int32BE` sign.** Battery current is a *signed* 32-bit value at `p[6..9]` (−3.50 A reads
   `fffffea2`). Use `BinaryPrimitives.ReadInt32BigEndian`, not an unsigned read.
7. **Exact malformed strings.** `"battery frame has 2 bytes, expected 53"` is asserted verbatim.
8. **`DateTime` vs `Date`.** All core timestamps are `DateTimeOffset` (UTC-safe arithmetic); the
   debounce, the 60 s runtime window and "Updated N s ago" all compare intervals, never clocks.
9. **Threading.** BLE `ValueChanged` and timers arrive on background threads; everything that
   touches `TelemetryStore` marshals through the `Dispatcher`. The core types stay plain and
   single-threaded, exactly as the Swift ones are `@MainActor`.

## 7. BLE on Windows

As the handoff §7 prescribes, plus what the environment check showed:

- Active `BluetoothLEAdvertisementWatcher`, match `LocalName` prefix `YIchu`, no service filter
  (the station advertises `0x1811`, not `0xABF0`).
- Remember **both** the `BluetoothAddress` and the advertised name in `settings.json`: the address
  is `98A3164B29D2` while the name says `29D0`, so the name cannot be derived from the address.
  Fast path on later launches: `BluetoothLEDevice.FromBluetoothAddressAsync` with the remembered
  name for the title bar, falling back to a scan.
- `GetGattServicesForUuidAsync(ABF0, Uncached)` → `GetCharacteristicsForUuidAsync(ABF1, Uncached)`
  → CCCD `Notify`. Writing the CCCD is the standard subscribe and is **not** a write to `0xABF1`;
  nothing else is ever written. Every `GattCommunicationStatus` is checked and logged.
- `GattSession.MaintainConnection = true`; strong fields for device, service and characteristic
  (GC'd references silently stop `ValueChanged`).
- Reconnect on `ConnectionStatusChanged`, backoff 5 s → 60 s; `Unreachable` means another central
  holds the station.
- **Release for Android App**: stop the watcher, write `None` to the CCCD, dispose session →
  characteristic → service → device, state `Released for Android app`, no reconnect until
  **Reconnect**.
- Radio off/on via `BluetoothAdapter.GetDefaultAsync()` + `Radio.StateChanged` → `Bluetooth is off`.

## 8. UI

Handoff §8, with one measured change: `FluentWindow` with Mica, **960×760 (min 780×680)** — at 580 high the
history chart had no room left at all, while 680 keeps a readable plot and still fits the 960-px-tall desktop; dark by default following
the system theme, Growatt green `#7EC137` accent, amber `#FFC542` at ≤ 20%, red `#E5484D` at ≤ 10%,
Segoe UI Variable with tabular figures.

1. Title bar: icon, "Power Meter", `INFINITY 1000 29D0`, connection pill.
2. Hero row: animated 250° **battery ring** (percentage ≈56 pt, status line under it) and the
   **power-flow diagram** (Grid + Solar → Battery → AC out + USB out, dots flowing at a speed set
   by the watts, dim when idle, outage badge on Grid when on battery).
3. Cards: Input (AC / Solar / Total), Output (AC / USB / Total), Battery (Voltage / Current /
   Power / Temperature) — the same rows as `docs/screenshot.png`.
4. History card: LiveCharts2, last 30 minutes in memory, input W and output W as smooth lines with
   gradient fills, battery % on a secondary axis.
5. Footer: `Updated 1 s ago`, **Release for Android App** / **Reconnect**,
   **Record Raw Frames** / **Stop Recording** (file name while recording), **Settings**.

Settings: Battery Capacity (Wh) with inline validation, Outage Alerts, Low Battery Alerts,
notification status + **Send Test Alert** + a link to `ms-settings:notifications`, Launch at Login,
Start Minimised, Theme.

Tray: live battery icon rendered at 16/20/24/32 px (green/amber/red, bolt when charging, slash when
disconnected), tooltip `95% · 94 W · On Battery`, left-click flyout (~360 px, the macOS panel's
content), right-click menu, close-to-tray, **Quit** exits.

Polish: Per-Monitor V2 DPI manifest, automation names and keyboard access on every control,
animations respect `SystemParameters.ClientAreaAnimation`, no layout shift when values change
width, `.ico` at 16/24/32/48/64/256 built from `docs/icon.png`.

**Toast prerequisite.** An unpackaged WPF app must own an AppUserModelID for toasts to show its
name and icon and to appear under Settings → Notifications. On first run the app registers
`HKCU\Software\Classes\AppUserModelId\<AUMID>` (DisplayName "Power Meter", IconUri → the `.ico`)
and calls `SetCurrentProcessExplicitAppUserModelID`. If that ever fails, the Settings page says so
instead of silently dropping alerts — the macOS app does the same with its "Blocked by macOS" line.

## 9. Tests

`Tests/PowerMeterCoreTests` has **56 `@Test` functions**, which expand to **71 cases** once the
parameterised ones are counted (4 CRC frames, 3 discharge values, 4 + 4 + 5 capacity strings). All
56 port, as xUnit `[Fact]`/`[Theory]`, with the same expectations — the replay counts (463 / 349 /
405 frames, 0 rejected), the band assertions, `firstChange` at t = 15–17 s, the exact strings.

- The three fixtures are **linked** into the test project (`Content Include="..\..\..\Tests\...\Fixtures\*.tsv"`,
  `LinkBase="Fixtures"`, copy to output) rather than duplicated, so the Windows tests and the macOS
  tests can never drift. If `windows/` becomes its own repo (§13 Q1) they get copied instead.
- **Result: 58 test methods → 77 cases, all passing.** The 56 Swift `@Test` functions expand to 71
  cases; the 6 extra cases are `Frame` structural equality, the two validation messages asserted
  verbatim, and four locale/parsing cases (`Infinity`, `NaN`, `1,000`, `١٠٠٠`) that .NET would
  otherwise accept where Swift rejects them.
- Still to add at their own milestones: the recorder's line format round-tripping through the
  fixture loader (milestone 5, when `FrameRecorder` exists) and the cheap view-model tests the
  handoff asks for — status line text, tray tooltip, colour thresholds — driven by `ReplaySource`
  (milestone 3).

## 10. How the build runs from here (WSL → Windows)

This agent is in WSL2; WPF builds and runs on Windows. Verified working, so no fallback needed:

- Sources live in the repo at `/home/hamed/src/own/growatt_power_metrics/windows`, which Windows
  reaches as `\\wsl.localhost\Ubuntu\home\hamed\src\own\growatt_power_metrics\windows`.
- Build, test and run are `powershell.exe -Command "& $env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe ..."`
  against that path. **The SDK is user-scoped and deliberately not on the PATH** (`-NoPath`), so it
  is always invoked by full path; nothing about the user's own shells changed. A Release build of a
  WPF project over the UNC path takes ~10 s, a cold restore ~31 s — fast enough to iterate, so the
  `obj/`-redirection and Windows-clone fallbacks stay unused.
- `windows/README.md` will also document the ordinary machine-wide install
  (`winget install --id Microsoft.DotNet.SDK.10 -e`) for anyone building this normally.
- Two network quirks worth remembering: `dotnet-install.ps1` hung indefinitely here with nothing
  downloaded, and `builds.dotnet.microsoft.com` only gives ~0.9 MB/s, so the SDK was fetched from
  the WSL side and extracted with Windows `tar.exe`. `api.nuget.org` is fast from both sides, so
  package restore is unaffected. A proxy is *configured but disabled* in the user's Internet
  Settings (`127.0.0.1:10808`), which may explain the CDN behaviour.
- **Running the app from here needs two things**, both found by smoke test and both fixed:
  1. `DOTNET_ROOT=%LOCALAPPDATA%\Microsoft\dotnet` in the launched process's environment. A
     framework-dependent apphost `.exe` only probes the *machine-wide* runtime, so without it the
     app dies on a "You must install .NET Desktop Runtime" dialog even though the runtime is
     installed. (The shipped Velopack build is self-contained, so this is a dev-loop concern only.)
  2. Launch from a **local** copy of the build output (`%LOCALAPPDATA%\PowerMeterDev\app`), not
     from the UNC path, with **`Start-Process`** (it inherits `DOTNET_ROOT` from the calling shell).
     *Not* `ProcessStartInfo { UseShellExecute = false }`: the child inherits the WSL interop
     console handles and was gone about a minute after the launching `powershell.exe` returned, with
     no crash recorded (seen 2026-12-02).
- Screenshots for the look review: `Graphics.CopyFromScreen` after waiting for `MainWindowHandle`,
  writing PNGs I read back directly — verified end to end on a scratch WPF app. The desktop is
  **1536×960 logical**, so the 960×640 default window and the 780×580 minimum both fit with room
  to spare; the layout gets checked at that size, not just in the abstract.

## 11. Steps

Each milestone ends with a report, as the handoff asks.

| # | Milestone | Gate |
|---|---|---|
| 1 | Plan approved, questions answered | this file |
| 2 | ✅ **Done.** Solution skeleton; `PowerMeter.Core` + all §9 tests | `dotnet test` **77 passed, 0 failed**; `dotnet build -c Release --no-incremental` **0 warnings, 0 errors**; every file ≤ 216 lines |
| 3 | ✅ **Done.** `ITelemetrySource`, `ReplaySource`, `DispatcherSource`, `BleClient`, `AppSettings`, rolling file log, debug window | `--replay` drives the real UI; **live 2026-12-02**: `YIchu:98A3164B29D0` found at −62 dBm, link up in 6 s, ABF1 subscribed, readings flowing (106 W in, 98 W out, 100 %, 33.28 V, 34.9 °C). First service discovery always throws `0x80070016` and the retry succeeds; after a killed process the next connect can get ABF1 `AccessDenied` once and recovers by itself in ~20 s |
| 4 | ✅ **Done.** Main window, full §8 design | Replay **and live**; the flow diagram's centre is the station drawn as a device (handle, screen with charge and level bar, outlets that light while in use, status light green/amber/grey), checked live and at 780×680; the user approved the look. The history chart now always spans the half hour ending now (it used to stretch a few seconds across the card and label an empty one `00:10…00:00`) |
| 5 | ✅ **Done.** Tray icon + flyout + menu, toasts, settings, recorder, launch at login, single instance | **Done**: tray (icon per DPI and taskbar theme, tooltip, flyout, menu, close-to-tray, Quit, `--minimized`, single instance, Efficiency Mode off). **Toasts**: macOS wording (`AlertText` in Core, tested verbatim), per-switch gating, high priority for outage and low battery, click opens the window, status line + **Send Test Alert** + link in Settings; switches now save on click. Verified live: an outage from `steady-93w.tsv` and the test alert both toasted. **Launch at Login**: `HKCU\…\Run\GrowattPowerMeter` = `"<exe>" --minimized`, read back as the truth; points at the Velopack stub when running from `current\`; repaired at startup only if its exe is gone (a dev build never takes over the installed app's entry); reports Windows' own Startup-apps switch with a link instead of overriding it; warns that a framework-dependent dev build can't start at sign-in. Verified live: on, Windows-off note, repair of a moved path, a sign-in style start to the tray, off. **Theme**: System / Dark / Light in Settings, applied at once to every window; System follows Windows' app mode live (verified by flipping it); Growatt green is the accent on both themes, with explicit shades because WPF-UI's derived ones wash out to a pastel; status text has a darker amber and red on light. **`.ico`**: 16–256 px from `docs/icon.png` by `windows/scripts/make-ico.ps1`, used for the exe and the window. **Open**: toast click → window, to be confirmed by hand |
| 6 | ✅ **Done.** Packaging with Velopack (§11.1); SmartScreen note in the release notes | `windows/scripts/pack.ps1` → self-contained win-x64 publish → `vpk pack` (≈ 86 MB package, ≈ 93 MB `Setup.exe`). Verified live 2026-12-03: silent install to `%LOCALAPPDATA%\GrowattPowerMeter` with Start-menu and desktop shortcuts and an Apps entry "Power Meter 1.0.0"; the installed app ran self-contained and connected; **Check Now** against the real GitHub releases skipped the macOS release and said up to date; a 1.0.1 test release (delta: 6 of 439 files) downloaded from a local feed and applied on **Restart to Update** in ~5 s; Launch at Login pointed at the stub and started to the tray with no `DOTNET_ROOT`; `Update.exe uninstall` removed the app, shortcuts, Apps entry, Run and StartupApproved values and both toast keys, and kept settings and logs |
| 7 | ✅ **Done**, bar publishing. Docs: Windows section in `README.md` (with `docs/windows-screenshot.png`), `windows/README.md`, release notes, GitHub release | README covers both apps; the install links now go to the Releases page rather than `latest`, since the newest release may be the other platform's. Windows releases are tagged `windows-v<version>`. Final `GrowattPowerMeter-win-Setup.exe` 1.0.0 smoke-tested (install, run, uninstall); its SHA-256 is in the release notes. **Open:** create the `windows-v1.0.0` release with every file from `windows/Releases` (the user's step) |

### 11.0 Test runner: the .NET 10 / xunit.v3 trap

The .NET 10 SDK **removed the VSTest path for Microsoft.Testing.Platform projects**, which is what
xunit.v3 is. A conventional `Microsoft.NET.Test.Sdk` + `xunit.runner.visualstudio` project fails the
build outright with *"Testing with VSTest target is no longer supported by Microsoft.Testing.Platform
on .NET 10 SDK and later."* So the test project carries **only `xunit.v3`** (it is self-executing,
`OutputType=Exe`), and `dotnet test` is opted in to the new runner by `windows/global.json`:

```json
{ "test": { "runner": "Microsoft.Testing.Platform" } }
```

`dotnet.config` is *not* the opt-in for this SDK — `dotnet test --help` names global.json. Worth
knowing before anyone "fixes" the test project back to the familiar shape.

### 11.1 Velopack specifics

- `VelopackApp.Build().Run()` is the **first** statement in `Main`, before any window or BLE work:
  Velopack re-invokes the exe with install / update / uninstall hooks and the app must hand those
  back immediately.
- `UpdateManager` against a GitHub release source: check a minute after launch and every 6 h, then a
  quiet "Version x is ready" row with **Restart to Update** in Settings rather than an interrupting
  dialog (this app's whole point is sitting in the tray unattended). A downloaded update also
  applies by itself on the next start (Velopack's auto-apply). `POWERMETER_UPDATE_SOURCE` points the
  app at a folder or URL instead, to test a release before publishing it. Velopack's GitHub source
  skips releases without `releases.win.json`, so the macOS releases on the same page are harmless —
  but it reads only the most recent releases, so many macOS releases in a row after the last Windows
  one would hide it.
- Build: `windows/scripts/pack.ps1 [-Version x.y.z]` = `dotnet publish -c Release -r win-x64
  --self-contained` → `vpk pack --packId GrowattPowerMeter --packTitle "Power Meter" --runtime win-x64
  --aumid Growatt.PowerMeter --noPortable --icon PowerMeter.ico` into `windows/Releases` (git-ignored).
  Without `--runtime` vpk labels the package x86. `--aumid` gives the shortcut the toasts' identity, and
  `Program.Main` sets the same one on the process. vpk is pinned (1.2.161) and installed to
  `%LOCALAPPDATA%\PowerMeterBuild\tools`: `dotnet tool` refuses a tool manifest on a `\\wsl.localhost`
  path ("came from another computer"), so it can't live in the repo.
- **Pack id `GrowattPowerMeter`, not `PowerMeter`.** Velopack installs per-user to
  `%LOCALAPPDATA%\<packId>` and removes that whole tree on uninstall. With the id `PowerMeter`
  that tree would swallow `%LOCALAPPDATA%\PowerMeter\Logs` — the handoff's recorder and log
  location — and an uninstall would delete the user's recordings. A distinct pack id keeps the two
  apart and leaves every documented path exactly as the handoff specifies.
- **Launch at login points at the Velopack stub**, `%LOCALAPPDATA%\GrowattPowerMeter\Power Meter.exe`
  (named after the pack title, beside `Update.exe`), not at `current\PowerMeter.exe`: the stub is what
  the shortcuts use and what survives an update. The registry value is
  rewritten on each launch if it has drifted, so an update can't silently break autostart.
- **Done in `Uninstaller.RemoveTraces`, run from `OnBeforeUninstallFastCallback`:**
- **The uninstall hook deletes the autostart entry** `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\GrowattPowerMeter`
  (and its `Explorer\StartupApproved\Run` twin), or sign-in tries to start an app that is gone.
- **The uninstall hook deletes the toast registration**: `HKCU\Software\Classes\AppUserModelId\Growatt.PowerMeter`
  (and Windows' own `...\Notifications\Settings\Growatt.PowerMeter`), or Windows keeps listing
  Power Meter under Settings → Notifications after it is gone.
- Velopack's own installer is unsigned too, so the SmartScreen note in the release notes covers
  the first run of the installer, not just the exe.

### 11.2 Running the app from this session

`dotnet build` over the UNC path, copy the output to `%LOCALAPPDATA%\PowerMeterDev\app`, launch
with `UseShellExecute = false` and `DOTNET_ROOT` set (§10), then capture the window with user32
**`PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT)`** rather than `CopyFromScreen`. PrintWindow renders
the window even when it is behind something else, so screenshots never depend on stealing focus from
whatever the user is doing — the first attempt captured the terminal sitting in front of the app.
The capture process also calls `SetProcessDpiAwarenessContext(-4)` so window rects and screen
coordinates agree on this 125 %-scaled display.

## 12. Risks

| Risk | Mitigation |
|---|---|
| **One BLE central at a time.** Live tests need the macOS app quit or *released* and the Android app closed. | Ask before each live run; the app's own Release button covers the other direction. |
| UNC-path builds from WSL | **Retired** — smoke-tested green (§2, §10). |
| Unpackaged toasts need an AUMID | §8; surfaced in the UI if registration fails. |
| LiveCharts2 ships no `net10.0` asset yet | Its `net8.0-windows10.0.19041` asset is compatible; if it misbehaves the chart falls back to a hand-drawn sparkline (the chart is new vs macOS, so it can't break parity). |
| Solar split still unconfirmed (no panel) | Same assumption as macOS, isolated in one line of the decoder: `solar = max(0, inputTotal − inputAC)`. Not re-derived. |
| Windows sleeping during an outage | Same limitation as the Mac; say so in the README. |
| SmartScreen on an unsigned build | "More info → Run anyway" documented in the release notes, for the installer and the exe. |
| Velopack install root colliding with the app's own data folder | Distinct pack id; see §11.1. |
| An update breaking launch-at-login | The Run key points at the version-stable stub and is re-checked on launch; see §11.1. |
| Battery capacity assumed 1000 Wh | Unchanged from macOS; it stays a setting. |

## 13. Answers from the user (handoff §12, 2026-12-02)

1. **Location** — `windows/` in this repo. So the fixtures get **linked**, not copied (§9).
2. **Packaging** — **Velopack with auto-update from GitHub releases** (§11.1).
3. **Scope** — **keep both** additions: the 30-minute history chart and the animated power-flow
   diagram.
4. **.NET 10 SDK** — install it user-scoped, no admin. **Done**, and the whole toolchain is
   verified green: see §2 and §10.

Still open, and not blocking: whether the machine stays within BLE range (a few metres through
walls) of the station in normal use. Windows already lists the station's ABF0 service from where
the machine sits now, so range is fine today; the answer only shapes how much the reconnect
backoff and the `Waiting for device` wording matter in daily use.
