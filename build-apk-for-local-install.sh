#!/usr/bin/env bash
# build-apk-for-local-install.sh
# Builds a Release-optimised APK of AfterTouch MAUI signed with the standard
# Android debug keystore (~/.android/debug.keystore, password "android").
# No extra setup required — anyone with the .NET SDK can run this.
#
# Usage:
#   ./build-apk-for-local-install.sh

set -euo pipefail

# ── constants ────────────────────────────────────────────────────────────────
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT="$SCRIPT_DIR/src/SoundTouch.Maui/SoundTouchMaui.csproj"
PUBLISH_DIR="$SCRIPT_DIR/src/SoundTouch.Maui/bin/Release/net10.0-android/publish"

# ── helpers ──────────────────────────────────────────────────────────────────
die() { echo "ERROR: $*" >&2; exit 1; }

require_cmd() {
  command -v "$1" >/dev/null 2>&1 || die "'$1' is not on PATH. $2"
}

# ── pre-flight checks ────────────────────────────────────────────────────────
require_cmd dotnet "Install the .NET SDK (https://dot.net/download)."

[[ -f "$PROJECT" ]] || die "Project not found at $PROJECT"

# ── build ────────────────────────────────────────────────────────────────────
echo "Building release APK (debug-signed)…"

dotnet publish "$PROJECT" \
  -f net10.0-android \
  -c Release \
  -p:AndroidPackageFormat=apk \
  -p:EmbedAssembliesIntoApk=true

# ── locate APK ───────────────────────────────────────────────────────────────
APK_PATH="$(find "$PUBLISH_DIR" -name "*-Signed.apk" | head -n 1)"

if [[ -z "$APK_PATH" ]]; then
  die "Build succeeded but no *-Signed.apk was found under $PUBLISH_DIR"
fi

echo ""
echo "✅ APK ready:"
echo "   $APK_PATH"
echo ""
echo "Share this file with friends. To install via USB:"
echo "   adb install -r \"$APK_PATH\""
