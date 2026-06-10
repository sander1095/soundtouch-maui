#!/usr/bin/env pwsh
# Run iOS Simulator (XCUITest + Appium) UI tests locally.
# Missing prerequisites are reported with install instructions.
# Requires PowerShell Core (pwsh) — install via: brew install powershell
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = Split-Path $PSScriptRoot
$Missing = $false

function Require([string]$Label, [scriptblock]$Test, [string]$Hint) {
    $ok = $false; try { $ok = [bool](& $Test 2>$null) } catch { $ok = $false }
    if ($ok) { Write-Host "  OK      $Label" -ForegroundColor Green }
    else {
        Write-Host "  MISSING $Label" -ForegroundColor Red
        Write-Host "          => $Hint"
        $script:Missing = $true
    }
}

Write-Host "`n=== Checking prerequisites ===" -ForegroundColor Cyan

if (-not $IsMacOS) {
    Write-Error "iOS Simulator tests require macOS."
    exit 1
}

Require ".NET 10 SDK" `
    { (dotnet --version 2>$null) -match '^10\.' } `
    "Download: https://dot.net"

Require "MAUI iOS workload" `
    { dotnet workload list 2>$null | Select-String -Quiet 'maui-ios' } `
    "Run: dotnet workload install maui-ios"

Require "Xcode" `
    { xcode-select -p 2>$null } `
    "Install from the Mac App Store, then: sudo xcodebuild -license accept"

Require "Node.js 20+" `
    { (node --version 2>$null) -match '^v(2\d|\d{3,})' } `
    "Download: https://nodejs.org"

Require "Appium" `
    { appium --version 2>$null } `
    "Run: npm install -g appium"

Require "Appium XCUITest driver" `
    { (appium driver list --installed 2>&1) -match 'xcuitest' } `
    "Run: appium driver install xcuitest"

if ($Missing) {
    Write-Host "`nInstall the items above, then re-run." -ForegroundColor Yellow
    exit 1
}

# --- Boot simulator and capture UDID ---
Write-Host "`n=== Booting iOS Simulator ===" -ForegroundColor Cyan

$udid = xcrun simctl list devices available -j | python3 -c @"
import json, sys
data = json.load(sys.stdin)
for runtime, devices in sorted(data['devices'].items(), reverse=True):
    for dev in devices:
        if 'iPhone' in dev['name'] and dev.get('isAvailable', True):
            print(dev['udid'])
            exit(0)
"@ 2>$null

if (-not $udid) {
    Write-Error "No available iPhone simulator found. Open Xcode → Window → Devices and Simulators to create one."
    exit 1
}

Write-Host "  Booting simulator $udid"
xcrun simctl boot $udid 2>$null; $true  # ignore 'already booted'
xcrun simctl bootstatus $udid -b

# --- Build artifacts ---
Write-Host "`n=== Building ===" -ForegroundColor Cyan

dotnet build "$Root/src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj" -c Release

dotnet build "$Root/src/SoundTouch.Maui/SoundTouchMaui.csproj" `
    -f net10.0-ios `
    -c Debug `
    -p:RuntimeIdentifier=iossimulator-arm64

# --- Run ---
Write-Host "`n=== Running iOS Simulator UI tests (UDID: $udid) ===" -ForegroundColor Cyan
$env:UI_TEST_PLATFORM = "ios"
$env:IOS_SIMULATOR_UDID = $udid
dotnet test "$Root/tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj" `
    --results-directory "$Root/artifacts/ui-tests-ios" `
    --logger "trx;LogFileName=ui-test-results.trx"
