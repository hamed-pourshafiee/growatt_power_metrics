#!/bin/bash
# Moves dist/PowerMeter.app into ~/Applications (quitting a running copy first) and opens it.
# It moves rather than copies, and unregisters the build path, so Spotlight/Launchpad list one app.
set -euo pipefail
cd "$(dirname "$0")/.."

lsregister=/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister
src="$PWD/dist/PowerMeter.app"
dest="$HOME/Applications/PowerMeter.app"
if [[ ! -d "$src" ]]; then
    echo "No $src: run scripts/build-app.sh first" >&2
    exit 1
fi

if pgrep -x PowerMeter >/dev/null; then
    osascript -e 'quit app id "local.powermeter"' || pkill -x PowerMeter
    sleep 1
fi

"$lsregister" -u "$src" || echo "install.sh: $src was not registered with Launch Services"
mkdir -p "$HOME/Applications"
rm -rf "$dest"
mv "$src" "$dest"
"$lsregister" -f "$dest"
touch "$dest"  # nudges Finder to drop a cached icon
open "$dest"
echo "Installed and opened $dest"
