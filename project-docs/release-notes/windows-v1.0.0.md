Power Meter for Windows shows the live readings of a Growatt INFINITY 1000 power station over Bluetooth, from the system tray, so you don't need the Android app to check on it. It is the Windows version of the macOS app (v1.0.0).

Unofficial: not affiliated with or endorsed by Growatt. The app only reads from the station and never sends it commands.

## What it shows
- Battery %, temperature, voltage, current and power, plus the time left while on battery
- AC and solar input, and AC, USB and total output
- Whether the station is on grid, charging or on battery
- A power-flow diagram of where the power is going, and a chart of the last 30 minutes

## In the tray
- A live battery icon: green, amber at 20% or less, red at 10% or less, a bolt while charging, and a slash when disconnected
- A tooltip such as `95% · 94 W · On Battery`, and a summary panel when you click it
- Closing the window keeps Power Meter running in the tray, so it can still warn you of an outage. **Quit** in the tray menu ends it.

## Alerts
- Power outage, and power restored
- Battery at 20% and at 10%
- **Send Test Alert** in Settings checks that Windows lets the app show notifications

## Also
- **Launch at Login** and **Start Minimised**
- **Theme:** System, Dark or Light
- **Updates** download in the background and install when you restart the app

## Requirements
- Windows 10 version 2004 or later, or Windows 11, with Bluetooth
- Nothing else to install: the app brings its own .NET runtime, and it installs for your account only, without administrator rights
- The station accepts one Bluetooth connection at a time, so close the Android app first, or use **Release for Android App** in Power Meter to hand the station back to it

## Install
1. Download `GrowattPowerMeter-win-Setup.exe` and run it. The other files in this release are for the app's automatic updates; you don't need them.
2. The installer isn't signed, so Windows may show "Windows protected your PC". Click **More info**, then **Run anyway**. If your browser warns that the file isn't commonly downloaded, choose **Keep**.
3. Power Meter opens and finds the station within a few seconds. It adds shortcuts to the desktop and the Start menu.

To remove it, open Windows **Settings → Apps → Installed apps**, then **Power Meter → Uninstall**. Your settings and recordings are kept.

SHA-256 of `GrowattPowerMeter-win-Setup.exe`:
`ef61e4ae5a9288a185346e235903d302485a94c3c444ecd38b36396f2e6a0710`
