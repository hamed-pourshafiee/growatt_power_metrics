#!/bin/bash
# Builds dist/PowerMeter-<version>.dmg: the app plus an Applications shortcut (drag to install).
# The version comes from CFBundleShortVersionString in Resources/Info.plist.
set -euo pipefail
cd "$(dirname "$0")/.."

lsregister=/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister
scripts/build-app.sh
version="$(/usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" Resources/Info.plist)"
app="$PWD/dist/PowerMeter.app"
dmg="dist/PowerMeter-$version.dmg"

staging="$(mktemp -d -t powermeter-dmg)"
trap 'rm -rf "$staging"' EXIT
cp -R "$app" "$staging/PowerMeter.app"
ln -s /Applications "$staging/Applications"

rm -f "$dmg"
hdiutil create -volname "Power Meter $version" -srcfolder "$staging" -fs HFS+ -format UDZO -ov "$dmg" >/dev/null
hdiutil verify "$dmg" >/dev/null

# Don't leave a second copy of the app in dist/ for Spotlight and Launchpad to list.
"$lsregister" -u "$app" || echo "make-dmg.sh: $app was not registered with Launch Services"
rm -rf "$app"

echo "Built $dmg ($(du -h "$dmg" | cut -f1))"
shasum -a 256 "$dmg"
