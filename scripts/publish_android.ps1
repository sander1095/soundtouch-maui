#!/usr/bin/env pwsh
# Publish an unsigned debug Android APK locally.
# For a signed release APK/AAB, see RELEASE.md.
# Output: src/SoundTouch.Maui/bin/Release/net10.0-android/publish/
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

if ($Missing) {
    Write-Host "`nInstall the items above, then re-run." -ForegroundColor Yellow
    exit 1
}

Write-Host "`n=== Publishing Android debug APK ===" -ForegroundColor Cyan
Write-Host "NOTE: This builds an unsigned debug APK. For a signed release build, see RELEASE.md." -ForegroundColor Yellow

dotnet publish "$Root/src/SoundTouch.Maui/SoundTouchMaui.csproj" `
    -f net10.0-android `
    -c Release `
    -p:AndroidKeyStore=false `
    -p:AndroidPackageFormat=apk `
    -p:EmbedAssembliesIntoApk=true
if ($LASTEXITCODE -ne 0) { Write-Host "`nPublish failed." -ForegroundColor Red; exit $LASTEXITCODE }

$ApkPath = Get-ChildItem "$Root/src/SoundTouch.Maui/bin/Release/net10.0-android/publish" -Filter "*-Signed.apk" | Select-Object -First 1 -ExpandProperty FullName

Write-Host "`nAPK ready: $ApkPath" -ForegroundColor Green
Write-Host ""
Write-Host "To install via USB:"
Write-Host "   adb install -r `"$ApkPath`""
