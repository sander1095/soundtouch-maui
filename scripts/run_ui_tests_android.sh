#!/usr/bin/env bash
# Run Android (UIAutomator2 + Appium) UI tests locally.
# Missing prerequisites are reported with install instructions.
# Requires a running Android emulator — start one via Android Studio first.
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

require ".NET 10 SDK" \
    "Download: https://dot.net" \
    'dotnet --version | grep -q "^10\."'

require "MAUI Android workload" \
    "Run: dotnet workload install maui-android" \
    'dotnet workload list | grep -q "maui-android"'

require "Java 17+" \
    "Install via: brew install openjdk@17  or  sdk install java 17" \
    'java -version 2>&1 | grep -qE "version \"(1[7-9]|[2-9][0-9])"'

require "Android SDK (ANDROID_HOME)" \
    "Install Android Studio and set ANDROID_HOME to the SDK path" \
    'test -n "${ANDROID_HOME:-}" && test -d "${ANDROID_HOME}"'

require "adb" \
    "Add \$ANDROID_HOME/platform-tools to your PATH" \
    'adb version'

require "Node.js 20+" \
    "Download: https://nodejs.org" \
    'node --version | grep -qE "^v(2[0-9]|[3-9][0-9]|[1-9][0-9]{2,})"'

require "Appium" \
    "Run: npm install -g appium" \
    'appium --version'

require "Appium UIAutomator2 driver" \
    "Run: appium driver install uiautomator2" \
    'appium driver list --installed 2>&1 | grep -q "uiautomator2"'

if [[ "$MISSING" -ne 0 ]]; then
    echo ""
    echo "Install the items above, then re-run."
    exit 1
fi

# --- Check for a running Android emulator ---
DEVICES=$(adb devices 2>/dev/null | grep -c "emulator" || true)
if [[ "$DEVICES" -eq 0 ]]; then
    echo ""
    echo "ERROR: No Android emulator is running."
    echo "Start one in Android Studio: Device Manager → click the play button next to a virtual device."
    echo "Recommended AVD: Pixel 5 (API 35, x86_64)."
    exit 1
fi
echo "  OK      Android emulator running"

# --- Build artifacts ---
echo ""
echo "=== Building ==="

dotnet build "$ROOT/src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj" -c Release

dotnet build "$ROOT/src/SoundTouch.Maui/SoundTouchMaui.csproj" \
    -f net10.0-android \
    -c Debug \
    -p:AndroidKeyStore=false

# --- Run ---
echo ""
echo "=== Running Android UI tests ==="
export UI_TEST_PLATFORM=android
dotnet test "$ROOT/tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj" \
    --results-directory "$ROOT/artifacts/ui-tests-android" \
    --logger "trx;LogFileName=ui-test-results.trx"
