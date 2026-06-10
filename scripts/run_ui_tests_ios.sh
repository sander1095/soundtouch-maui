#!/usr/bin/env bash
# Run iOS Simulator (XCUITest + Appium) UI tests locally.
# Missing prerequisites are reported with install instructions.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
MISSING=0

require() {
    local label="$1" hint="$2"; shift 2
    if eval "$*" &>/dev/null 2>&1; then
        echo "  OK      $label"
    else
        echo "  MISSING $label  =>  $hint"
        MISSING=1
    fi
}

echo ""
echo "=== Checking prerequisites ==="

if [[ "$(uname)" != "Darwin" ]]; then
    echo "ERROR: iOS Simulator tests require macOS."
    exit 1
fi

require ".NET 10 SDK" \
    "Download: https://dot.net" \
    'dotnet --version | grep -q "^10\."'

require "MAUI iOS workload" \
    "Run: dotnet workload install maui-ios" \
    'dotnet workload list | grep -q "maui-ios"'

require "Xcode" \
    "Install from the Mac App Store, then run: sudo xcodebuild -license accept" \
    'xcode-select -p'

require "Node.js 20+" \
    "Download: https://nodejs.org" \
    'node --version | grep -qE "^v(2[0-9]|[3-9][0-9]|[1-9][0-9]{2,})"'

require "Appium" \
    "Run: npm install -g appium" \
    'appium --version'

require "Appium XCUITest driver" \
    "Run: appium driver install xcuitest" \
    'appium driver list --installed 2>&1 | grep -q "xcuitest"'

if [[ "$MISSING" -ne 0 ]]; then
    echo ""
    echo "Install the items above, then re-run."
    exit 1
fi

# --- Boot simulator and capture UDID ---
echo ""
echo "=== Booting iOS Simulator ==="

UDID=$(xcrun simctl list devices available -j | python3 -c "
import json, sys
data = json.load(sys.stdin)
for runtime, devices in sorted(data['devices'].items(), reverse=True):
    for dev in devices:
        if 'iPhone' in dev['name'] and dev.get('isAvailable', True):
            print(dev['udid'])
            exit(0)
" 2>/dev/null)

if [[ -z "$UDID" ]]; then
    echo "ERROR: No available iPhone simulator found."
    echo "Open Xcode → Window → Devices and Simulators to create one."
    exit 1
fi

echo "  Booting simulator $UDID"
xcrun simctl boot "$UDID" 2>/dev/null || true
xcrun simctl bootstatus "$UDID" -b

# --- Build artifacts ---
echo ""
echo "=== Building ==="

dotnet build "$ROOT/src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj" -c Release

dotnet build "$ROOT/src/SoundTouch.Maui/SoundTouchMaui.csproj" \
    -f net10.0-ios \
    -c Debug \
    -p:RuntimeIdentifier=iossimulator-arm64

# --- Run ---
echo ""
echo "=== Running iOS Simulator UI tests (UDID: $UDID) ==="
export UI_TEST_PLATFORM=ios
export IOS_SIMULATOR_UDID="$UDID"
dotnet test "$ROOT/tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj" \
    --results-directory "$ROOT/artifacts/ui-tests-ios" \
    --logger "trx;LogFileName=ui-test-results.trx"
