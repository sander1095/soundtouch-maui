#!/usr/bin/env bash
# Publish the Mac Catalyst app locally (unsigned — for distribution see RELEASE.md).
# Output: src/SoundTouch.Maui/bin/Release/net10.0-maccatalyst/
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
    echo "ERROR: Mac Catalyst publish requires macOS."
    exit 1
fi

require ".NET 10 SDK" \
    "Download: https://dot.net" \
    'dotnet --version | grep -q "^10\."'

require "MAUI workload" \
    "Run: dotnet workload install maui" \
    'dotnet workload list | grep -q "maui"'

require "Xcode" \
    "Install from the Mac App Store, then run: sudo xcodebuild -license accept" \
    'xcode-select -p'

if [[ "$MISSING" -ne 0 ]]; then
    echo ""
    echo "Install the items above, then re-run."
    exit 1
fi

echo ""
echo "=== Publishing Mac Catalyst app ==="
echo "NOTE: This builds an unsigned app. For App Store distribution, see RELEASE.md."

dotnet publish "$ROOT/src/SoundTouch.Maui/SoundTouchMaui.csproj" \
    -f net10.0-maccatalyst \
    -c Release \
    /p:_RequireCodeSigning=false

APP_PATH="$(find "$ROOT/src/SoundTouch.Maui/bin/Release/net10.0-maccatalyst" -name "*.app" -maxdepth 3 -type d | head -n 1)"

echo ""
echo "App ready: $APP_PATH"
echo ""
echo "To run it directly:"
echo "   open \"$APP_PATH\""
echo ""
echo "To install for all users, drag to /Applications:"
echo "   cp -r \"$APP_PATH\" /Applications/"
