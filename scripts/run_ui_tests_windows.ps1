#!/usr/bin/env pwsh
# Run Windows (WinUI 3 + Appium) UI tests locally.
# Missing prerequisites are reported with install instructions.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = Split-Path $PSScriptRoot
$Missing = $false

function Require([string]$Label, [scriptblock]$Test, [string]$Hint) {
    if (& $Test 2>$null) { Write-Host "  OK      $Label" -ForegroundColor Green }
    else {
        Write-Host "  MISSING $Label" -ForegroundColor Red
        Write-Host "          => $Hint"
        $script:Missing = $true
    }
}

Write-Host "`n=== Checking prerequisites ===" -ForegroundColor Cyan

if (-not $IsWindows) {
    Write-Error "Windows UI tests must run on Windows. On macOS/Linux use the CI workflow."
    exit 1
}

Require ".NET 10 SDK" `
    { (dotnet --version 2>$null) -match '^10\.' } `
    "Download: https://dot.net"

Require "MAUI Windows workload" `
    { dotnet workload list 2>$null | Select-String -Quiet 'maui-windows' } `
    "Run: dotnet workload install maui-windows"

Require "Node.js 20+" `
    { (node --version 2>$null) -match '^v(2\d|\d{3,})' } `
    "Download: https://nodejs.org"

Require "Appium" `
    { Get-Command appium -ErrorAction SilentlyContinue } `
    "Run: npm install -g appium"

Require "Appium Windows driver" `
    { (appium driver list --installed 2>$null) -match 'windows' } `
    "Run: appium driver install windows"

if ($Missing) {
    Write-Host "`nInstall the items above, then re-run." -ForegroundColor Yellow
    exit 1
}

# --- Build artifacts (fixtures will auto-start services) ---
Write-Host "`n=== Building ===" -ForegroundColor Cyan

dotnet build "$Root/src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj" -c Release

dotnet build "$Root/src/SoundTouch.Maui/SoundTouchMaui.csproj" `
    -f net10.0-windows10.0.19041.0 `
    -c Debug `
    -p:RuntimeIdentifierOverride=win-x64

# --- Run ---
Write-Host "`n=== Running Windows UI tests ===" -ForegroundColor Cyan
$env:UI_TEST_PLATFORM = "windows"
dotnet test "$Root/tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj" `
    --results-directory "$Root/artifacts/ui-tests-windows" `
    --logger "trx;LogFileName=ui-test-results.trx"
