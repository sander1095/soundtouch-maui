#!/usr/bin/env pwsh
# Publish the Windows (unpackaged, self-contained) app locally.
# Output: src\SoundTouch.Maui\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\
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

if (-not $IsWindows) {
    Write-Error "Windows publish must run on Windows."
    exit 1
}

Require ".NET 10 SDK" `
    { (dotnet --version 2>$null) -match '^10\.' } `
    "Download: https://dot.net"

Require "MAUI Windows workload" `
    { dotnet workload list 2>$null | Select-String -Quiet 'maui-windows' } `
    "Run: dotnet workload install maui-windows"

if ($Missing) {
    Write-Host "`nInstall the items above, then re-run." -ForegroundColor Yellow
    exit 1
}

Write-Host "`n=== Publishing Windows app ===" -ForegroundColor Cyan
dotnet publish "$Root/src/SoundTouch.Maui/SoundTouchMaui.csproj" `
    -f net10.0-windows10.0.19041.0 `
    -c Release `
    -p:RuntimeIdentifierOverride=win-x64 `
    -p:WindowsPackageType=None `
    -p:WindowsAppSDKSelfContained=true
if ($LASTEXITCODE -ne 0) { Write-Host "`nPublish failed." -ForegroundColor Red; exit $LASTEXITCODE }

$PublishDir = "$Root\src\SoundTouch.Maui\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish"
$ExePath = Join-Path $PublishDir "SoundTouchMaui.exe"

Write-Host "`nEXE ready: $ExePath" -ForegroundColor Green
Write-Host ""
Write-Host "The entire publish folder must stay together — copy the whole folder to share:"
Write-Host "   $PublishDir"
Write-Host ""
Write-Host "To run directly:"
Write-Host "   Start-Process `"$ExePath`""
