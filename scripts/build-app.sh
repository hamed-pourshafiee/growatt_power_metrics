#!/bin/bash
# Builds dist/PowerMeter.app from the release binary and signs it ad hoc (local use only).
set -euo pipefail
cd "$(dirname "$0")/.."

swift build -c release
bin_dir="$(swift build -c release --show-bin-path)"
app="dist/PowerMeter.app"

rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$bin_dir/PowerMeter" "$app/Contents/MacOS/PowerMeter"
cp Resources/Info.plist "$app/Contents/Info.plist"
cp Resources/AppIcon.icns "$app/Contents/Resources/AppIcon.icns"  # regenerate: swift scripts/make-icon.swift Resources/AppIcon.icns
plutil -lint "$app/Contents/Info.plist" >/dev/null

codesign --force --sign - --identifier local.powermeter "$app"
codesign --verify --strict --verbose=1 "$app"
echo "Built $app"
