#!/bin/bash
# Test gate. Passes the Swift Testing macro plugin folder explicitly: without it, the Command Line
# Tools' build engine intermittently leaves the plugin out of the compile ("plugin for module
# 'TestingMacros' not found"), because it sits in a `testing` subfolder of the plugin directory.
set -euo pipefail
cd "$(dirname "$0")/.."

plugins="$(dirname "$(xcrun --find swift)")/../lib/swift/host/plugins/testing"
exec swift test -Xswiftc -plugin-path -Xswiftc "$plugins" "$@"
