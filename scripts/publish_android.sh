#!/usr/bin/env bash
# Publish an unsigned debug Android APK locally.
# For a signed release APK/AAB, see RELEASE.md.
# Output: src/SoundTouch.Maui/bin/Release/net10.0-android/publish/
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

if [[ "$MISSING" -ne 0 ]]; then
    echo ""
    echo "Install the items above, then re-run."
    exit 1
fi

echo ""
echo "=== Publishing Android debug APK ==="
echo "NOTE: This builds an unsigned debug APK. For a signed release build, see RELEASE.md."

dotnet publish "$ROOT/src/SoundTouch.Maui/SoundTouchMaui.csproj" \
    -f net10.0-android \
    -c Release \
    -p:AndroidKeyStore=false \
    -p:AndroidPackageFormat=apk \
    -p:EmbedAssembliesIntoApk=true

APK_PATH="$(find "$ROOT/src/SoundTouch.Maui/bin/Release/net10.0-android/publish" -name "*-Signed.apk" | head -n 1)"

echo ""
echo "APK ready: $APK_PATH"
echo ""
echo "To install via USB:"
echo "   adb install -r \"$APK_PATH\""
