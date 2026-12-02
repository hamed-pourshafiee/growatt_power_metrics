# Power Meter for Windows

The Windows version of Power Meter: a WPF app (.NET 10) that reads the Growatt INFINITY 1000 over
Bluetooth LE and sits in the system tray. What it does and how to install it are in the
[main README](../README.md); this file is for building, testing and releasing it.

The port follows [project-docs/windows-port-handoff.md](../project-docs/windows-port-handoff.md),
and [project-docs/windows-plan.md](../project-docs/windows-plan.md) records the decisions and what
was verified live. The protocol and the behaviour are defined once, for both apps, in
[project-docs/plan.md](../project-docs/plan.md).

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11, with Bluetooth LE.
- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). No Visual Studio needed.
  A user-scoped install works; the scripts find `dotnet` on `PATH` or in
  `%LOCALAPPDATA%\Microsoft\dotnet`.

## Commands

Run from `windows\`:

```powershell
dotnet test PowerMeter.slnx -c Release          # 114 tests; the release gate is 0 failed
dotnet build PowerMeter.slnx -c Release          # warnings are errors, so this must stay clean
dotnet run --project src\PowerMeter.App -c Release
powershell -ExecutionPolicy Bypass -File scripts\pack.ps1   # build the installer into Releases\
powershell -ExecutionPolicy Bypass -File scripts\make-ico.ps1   # redraw the .ico from docs\icon.png
```

`dotnet test` uses Microsoft.Testing.Platform (set in `global.json`). The usual
`Microsoft.NET.Test.Sdk` setup fails on .NET 10 with xunit.v3; the plan's §11.0 explains why, so
don't "fix" the test project back to that shape.

**App options**, for `PowerMeter.exe` or after `dotnet run ... --`:

| Option | What it does |
|---|---|
| `--replay <capture.tsv> [--loop]` | Drives the whole UI from a recording instead of Bluetooth, e.g. `..\Tests\PowerMeterCoreTests\Fixtures\steady-93w.tsv` (an outage). The station can stay with another app. |
| `--minimized` | Starts in the tray, as Launch at Login does. |
| `--debug-window` | A plain window listing every decoded field, with no tray. |

Only one live copy runs at a time; starting another brings the first one to the front. A
`--replay` copy can run beside it.

## Layout

- `src/PowerMeter.Core` (`net10.0`): frames, CRC, decoding, grid/battery state, alerts, the
  time-left estimate, formatting, the replay source and the telemetry store. No Windows APIs, so it
  is fully tested, including replays of captures from a real station.
- `src/PowerMeter.App` (`net10.0-windows10.0.19041.0`):
  - `Ble/`: the WinRT Bluetooth client. It never writes to characteristic `0xABF1`.
  - `Views/`, `Controls/`: the main window (battery ring, power-flow diagram, cards, history chart)
    and Settings.
  - `Tray/`: the live tray icon, its panel and menu.
  - `Services/`: settings, notifications, launch at login, theme, updates, the frame recorder, the
    log file, single instance and the uninstall cleanup.
  - `Program.cs`: the entry point. Velopack's hooks run there before WPF starts.
- `tests/PowerMeter.Core.Tests`: xunit.v3. The fixtures are linked from the Mac app's
  `Tests/PowerMeterCoreTests/Fixtures` at the repo root, so both apps are tested against the same
  recordings.
- `scripts/`: `pack.ps1` (installer) and `make-ico.ps1` (icon).

## Where it keeps things

| What | Where |
|---|---|
| The installed app | `%LOCALAPPDATA%\GrowattPowerMeter` (the Velopack pack id, kept apart from the data below so an uninstall can't delete recordings) |
| Settings | `%APPDATA%\PowerMeter\settings.json` |
| Log and recordings | `%LOCALAPPDATA%\PowerMeter\Logs` (logs are kept for 14 days, recordings until you delete them) |
| Launch at Login | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\GrowattPowerMeter` |
| Toast identity | `HKCU\Software\Classes\AppUserModelId\Growatt.PowerMeter` |

Uninstalling removes the app and the two registry entries, and keeps the settings, logs and
recordings.

## Releasing

1. Set `<Version>` in `Directory.Build.props`.
2. Write `project-docs/release-notes/windows-v<version>.md`. The pack script hands it to Velopack.
3. Run `scripts\pack.ps1`. It publishes a self-contained win-x64 build and runs `vpk pack`,
   writing into `windows\Releases\` (git-ignored):
   - `GrowattPowerMeter-win-Setup.exe`, the installer people download;
   - `GrowattPowerMeter-<version>-full.nupkg`, plus a `-delta.nupkg` when the previous release is
     still in `Releases\`;
   - `releases.win.json`, the feed installed copies check, plus `assets.win.json` and `RELEASES`.
   Keep the previous release's files in `Releases\` before packing, so Velopack can build a delta.
4. Test it before publishing. Install the new `Setup.exe` over an older install, or point an
   installed copy at the folder: start it with
   `$env:POWERMETER_UPDATE_SOURCE = "<path to Releases>"`, then use **Settings → Updates →
   Check Now** and **Restart to Update**.
5. Create a GitHub release tagged `windows-v<version>`, paste the release notes, and attach
   **every** file from step 3. `releases.win.json` has to be there, or installed copies won't see
   the release.

Installed copies check the repository's releases a minute after they start and every 6 hours.
Velopack skips releases that have no `releases.win.json`, such as the Mac ones, but it reads only
the most recent few, so don't let many Mac releases pile up after the last Windows one.

`vpk` (pinned in `pack.ps1`) is installed to `%LOCALAPPDATA%\PowerMeterBuild\tools` rather than
as a repo tool: `dotnet tool` won't run from a `\\wsl.localhost` path.

## Notes

- **One Bluetooth connection.** The station accepts one connection at a time. Quit the Mac app or
  use its **Release for Android App**, and close the Android app, before testing live.
- **After a crash or a killed process**, the station may refuse the next connection
  (`AccessDenied` on `0xABF1`) for about 20 seconds. The app retries until it works.
- **Developing from WSL.** The sources can live in WSL. Builds over the `\\wsl.localhost` path
  work, but run the result from a local folder: the plan's §10 and §11.2 describe the loop used
  to build this.
- **Rules,** shared with the Mac app: files ≤ 300 lines, methods ≤ 50 lines, every error logged,
  never swallowed, and nothing ever written to the station.
