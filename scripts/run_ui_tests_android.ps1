#!/usr/bin/env pwsh
# Run Android (UIAutomator2 + Appium) UI tests locally.
# Missing prerequisites are reported with install instructions.
# Requires a running Android emulator — start one via Android Studio first.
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

Require ".NET 10 SDK" `
    { (dotnet --version 2>$null) -match '^10\.' } `
    "Download: https://dot.net"

Require "MAUI Android workload" `
    { dotnet workload list 2>$null | Select-String -Quiet 'maui-android' } `
    "Run: dotnet workload install maui-android"

Require "Java 17+" `
    { (java -version 2>&1) -match '"(1[7-9]|[2-9]\d)' } `
    "Install JDK 17+: winget install Microsoft.OpenJDK.17  or  https://adoptium.net"

Require "Android SDK (ANDROID_HOME)" `
    { $env:ANDROID_HOME -and (Test-Path $env:ANDROID_HOME) } `
    "Install Android Studio and set ANDROID_HOME to the SDK path"

Require "adb" `
    { Get-Command adb -ErrorAction SilentlyContinue } `
    "Add `$ANDROID_HOME\platform-tools to your PATH"

Require "Node.js 20+" `
    { (node --version 2>$null) -match '^v(2\d|\d{3,})' } `
    "Download: https://nodejs.org"

Require "Appium" `
    { Get-Command appium -ErrorAction SilentlyContinue } `
    "Run: npm install -g appium"

Require "Appium UIAutomator2 driver" `
    { (appium driver list --installed 2>&1) -match 'uiautomator2' } `
    "Run: appium driver install uiautomator2"

if ($Missing) {
    Write-Host "`nInstall the items above, then re-run." -ForegroundColor Yellow
    exit 1
}

# --- Check for a running Android emulator ---
$devices = adb devices 2>$null | Select-String 'emulator'
if (-not $devices) {
    Write-Host ""
    Write-Host "ERROR: No Android emulator is running." -ForegroundColor Red
    Write-Host "Start one in Android Studio: Device Manager → click the play button next to a virtual device."
    Write-Host "Recommended AVD: Pixel 5 (API 35, x86_64)."
    exit 1
}
Write-Host "  OK      Android emulator running" -ForegroundColor Green

# --- Build artifacts ---
Write-Host "`n=== Building ===" -ForegroundColor Cyan

dotnet build "$Root/src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj" -c Release

dotnet build "$Root/src/SoundTouch.Maui/SoundTouchMaui.csproj" `
    -f net10.0-android `
    -c Debug `
    -p:AndroidKeyStore=false

# --- Run ---
Write-Host "`n=== Running Android UI tests ===" -ForegroundColor Cyan
$env:UI_TEST_PLATFORM = "android"
dotnet test "$Root/tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj" `
    --results-directory "$Root/artifacts/ui-tests-android" `
    --logger "trx;LogFileName=ui-test-results.trx"
