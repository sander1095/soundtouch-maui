#!/usr/bin/env pwsh
# Publish the Mac Catalyst app locally (unsigned — for distribution see RELEASE.md).
# Output: src/SoundTouch.Maui/bin/Release/net10.0-maccatalyst/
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
    Write-Error "Mac Catalyst publish requires macOS."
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

if ($Missing) {
    Write-Host "`nInstall the items above, then re-run." -ForegroundColor Yellow
    exit 1
}

Write-Host "`n=== Publishing Mac Catalyst app ===" -ForegroundColor Cyan
Write-Host "NOTE: This builds an unsigned app. For App Store distribution, see RELEASE.md." -ForegroundColor Yellow

dotnet publish "$Root/src/SoundTouch.Maui/SoundTouchMaui.csproj" `
    -f net10.0-maccatalyst `
    -c Release `
    /p:_RequireCodeSigning=false
if ($LASTEXITCODE -ne 0) { Write-Host "`nPublish failed." -ForegroundColor Red; exit $LASTEXITCODE }

$AppPath = Get-ChildItem "$Root/src/SoundTouch.Maui/bin/Release/net10.0-maccatalyst" -Filter "*.app" -Recurse -Depth 3 -Directory | Select-Object -First 1 -ExpandProperty FullName

Write-Host "`nApp ready: $AppPath" -ForegroundColor Green
Write-Host ""
Write-Host "To run it directly:"
Write-Host "   open `"$AppPath`""
Write-Host ""
Write-Host "To install for all users, drag to /Applications:"
Write-Host "   cp -r `"$AppPath`" /Applications/"
