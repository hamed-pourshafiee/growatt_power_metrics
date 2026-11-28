# PowerMeter

macOS menu-bar app that reads an INFINITY 1000 power station over Bluetooth LE.
Plan and the decoded protocol: `project-docs/plan.md` (§3 is the field table).

## Stack
- Swift 6 + SwiftUI + CoreBluetooth, Swift package, macOS 14+. Built with the Command Line
  Tools only (no Xcode). This project is a deliberate exception to the global
  "all new files TypeScript" rule.
- `PowerMeterCore`: pure Swift (frames, decoding, state, alerts). No CoreBluetooth or SwiftUI
  here, so it stays testable.
- `PowerMeter`: the app (BLE client, store, UI, notifications).

## Commands
- Test gate: `scripts/test.sh`, never bare `swift test` (see the traps below). Swift Testing,
  not XCTest, which the Command Line Tools lack.
- Release build: `swift build -c release`. Linker "search path not found" warnings come from
  the Command Line Tools layout and are expected.
- App bundle: `scripts/build-app.sh` → `dist/PowerMeter.app`; `scripts/install.sh` *moves* it to
  `~/Applications` and unregisters the build path, so only one Power Meter is ever listed.
- Release DMG: `scripts/make-dmg.sh` → `dist/PowerMeter-<version>.dmg` (version from Info.plist;
  bump `CFBundleShortVersionString` and `CFBundleVersion` first). Release notes live in
  `project-docs/release-notes/v<version>.md`; tag `v<version>`, then publish on GitHub with the DMG.
- App icon: `swift scripts/make-icon.swift Resources/AppIcon.icns [preview.png]` redraws it: gauge +
  bolt over the Growatt logo (`Resources/growatt-logo.png`, 182×31 px, supplied by the user), reversed
  for the dark tile. Personal use only; a larger or SVG logo would make the 1024 px size sharper.
- Live check without UI: `swift run PowerMeter --headless` prints decoded telemetry.
- Protocol tools (Python, `bleak`): `scripts/protocol/`. Captures are `epoch<TAB>hex` per
  notification; `analyze.py <file.tsv>` shows which bytes change.

## Toolchain traps (Command Line Tools, no Xcode)
- **No `@State`**: in this SDK it's a macro whose plugin (SwiftUIMacros) ships only with Xcode.
  Keep view state in `@Observable` classes (`PanelState`), which expand through the installed
  ObservationMacros plugin, and build bindings with `Binding(get:set:)`. `@AppStorage` works.
- Bare `swift test` intermittently fails with "plugin for module 'TestingMacros' not found":
  the build engine leaves `plugins/testing/libTestingMacros.dylib` out of the compile.
  `scripts/test.sh` passes that folder with `-plugin-path`; 6 of 6 runs passed with it, while
  without it the error came back on the first try. `--build-system native` crashes; keep the default.
- In zsh, `log` is a shell builtin: read the app's logs with
  `/usr/bin/log show --predicate 'subsystem == "local.powermeter"' --last 5m --info`.

## Rules
- **Read-only.** Never write to characteristic `0xABF1`. Commands are v2 and need the Android
  app's traffic captured first.
- The device accepts one BLE connection at a time. While the app is connected, the Android app
  can't connect; use "Release for Android app".
- A new field mapping needs a recorded fixture under `Tests/PowerMeterCoreTests/Fixtures/` and a
  test, plus the row in plan §3.
- Files ≤ 300 lines, functions ≤ 50 lines; log errors through `os.Logger`, never swallow them.
