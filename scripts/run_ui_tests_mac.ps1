#!/usr/bin/env pwsh
# Run Mac Catalyst (mac2 + Appium) UI tests locally.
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
    Write-Error "Mac Catalyst UI tests require macOS."
    exit 1
}

Require ".NET 10 SDK" `
    { (dotnet --version 2>$null) -match '^10\.' } `
    "Download: https://dot.net"

Require "MAUI workload" `
    { dotnet workload list 2>$null | Select-String -Quiet 'maui' } `
    "Run: dotnet workload install maui"

Require "Xcode" `
    { xcode-select -p 2>$null } `
    "Install from the Mac App Store, then: sudo xcodebuild -license accept"

Require "Node.js 20+" `
    { (node --version 2>$null) -match '^v(2\d|\d{3,})' } `
    "Download: https://nodejs.org"

Require "Appium" `
    { appium --version 2>$null } `
    "Run: npm install -g appium"

Require "Appium mac2 driver" `
    { (appium driver list --installed 2>&1) -match 'mac2' } `
    "Run: appium driver install mac2"

if ($Missing) {
    Write-Host ""
    Write-Host "NOTE: After installing Appium/Node, grant accessibility permission:" -ForegroundColor Yellow
    Write-Host "  System Settings → Privacy & Security → Accessibility → add the node binary"
    Write-Host "  (run 'which node' to find its path)"
    Write-Host ""
    Write-Host "Install the items above, then re-run." -ForegroundColor Yellow
    exit 1
}

# --- Build artifacts (fixtures will auto-start services) ---
Write-Host "`n=== Building ===" -ForegroundColor Cyan

dotnet build "$Root/src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj" -c Release

dotnet build "$Root/src/SoundTouch.Maui/SoundTouchMaui.csproj" `
    -f net10.0-maccatalyst `
    -c Debug `
    /p:_RequireCodeSigning=false

# --- Run ---
Write-Host "`n=== Running Mac Catalyst UI tests ===" -ForegroundColor Cyan
dotnet test "$Root/tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj" `
    --results-directory "$Root/artifacts/ui-tests-mac" `
    --logger "trx;LogFileName=ui-test-results.trx"
