#!/usr/bin/env bash
# Publish the iOS app for the Simulator (unsigned).
# For a real device or App Store build, code signing is required — see RELEASE.md.
# Output: src/SoundTouch.Maui/bin/Release/net10.0-ios/iossimulator-arm64/publish/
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
    echo "ERROR: iOS publish requires macOS."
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

if [[ "$MISSING" -ne 0 ]]; then
    echo ""
    echo "Install the items above, then re-run."
    exit 1
fi

echo ""
echo "=== Publishing iOS Simulator app ==="
echo "NOTE: This builds for the Simulator. For a real device/App Store build, see RELEASE.md."

dotnet publish "$ROOT/src/SoundTouch.Maui/SoundTouchMaui.csproj" \
    -f net10.0-ios \
    -c Release \
    -p:RuntimeIdentifier=iossimulator-arm64

APP_PATH="$(find "$ROOT/src/SoundTouch.Maui/bin/Release/net10.0-ios/iossimulator-arm64/publish" -name "*.app" -maxdepth 1 -type d | head -n 1)"

echo ""
echo "App ready: $APP_PATH"
echo ""
echo "To install on a booted simulator:"
echo "   xcrun simctl install booted \"$APP_PATH\""
