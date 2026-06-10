#!/usr/bin/env bash
# Run Mac Catalyst (mac2 + Appium) UI tests locally.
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
    echo "ERROR: Mac Catalyst UI tests require macOS."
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

require "Node.js 20+" \
    "Download: https://nodejs.org" \
    'node --version | grep -qE "^v(2[0-9]|[3-9][0-9]|[1-9][0-9]{2,})"'

require "Appium" \
    "Run: npm install -g appium" \
    'appium --version'

require "Appium mac2 driver" \
    "Run: appium driver install mac2" \
    'appium driver list --installed 2>&1 | grep -q "mac2"'

if [[ "$MISSING" -ne 0 ]]; then
    echo ""
    echo "NOTE: After installing Appium/Node, grant accessibility permission:"
    echo "  System Settings → Privacy & Security → Accessibility → add the node binary"
    echo "  (run 'which node' to find its path)"
    echo ""
    echo "Install the items above, then re-run."
    exit 1
fi

# --- Build artifacts (fixtures will auto-start services) ---
echo ""
echo "=== Building ==="

dotnet build "$ROOT/src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj" -c Release

dotnet build "$ROOT/src/SoundTouch.Maui/SoundTouchMaui.csproj" \
    -f net10.0-maccatalyst \
    -c Debug \
    /p:_RequireCodeSigning=false

# --- Run ---
echo ""
echo "=== Running Mac Catalyst UI tests ==="
dotnet test "$ROOT/tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj" \
    --results-directory "$ROOT/artifacts/ui-tests-mac" \
    --logger "trx;LogFileName=ui-test-results.trx"
