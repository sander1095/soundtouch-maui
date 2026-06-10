#!/usr/bin/env pwsh
# Run Windows (WinUI 3 + Appium) UI tests locally.
# Missing prerequisites are reported with install instructions.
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
    { (appium driver list --installed 2>&1) -match 'windows' } `
    "Run: appium driver install windows"

Require "WinAppDriver" `
    {
        ($env:APPIUM_WAD_PATH -and (Test-Path $env:APPIUM_WAD_PATH)) -or
        (Test-Path "C:\Program Files (x86)\Windows Application Driver\WinAppDriver.exe") -or
        (Test-Path "C:\Program Files\Windows Application Driver\WinAppDriver.exe")
    } `
    "Run (one-time, needs admin): appium driver run windows install-wad — or set APPIUM_WAD_PATH to a WinAppDriver.exe"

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

# --- Start services ---
# The UITests fixtures can auto-start the emulator + Appium, but on Windows the
# fixture's Process.Start("appium") can't resolve the appium.cmd shim. So we
# pre-start both here (as CI does); the fixtures detect and adopt them.
$artifacts = "$Root/artifacts/ui-tests-windows"
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

function Wait-Http([string]$Url, [string]$Name, [int]$Attempts = 60) {
    for ($i = 1; $i -le $Attempts; $i++) {
        try {
            $r = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 5 -ErrorAction Stop
            if ($r.StatusCode -eq 200) { return $true }
        } catch {}
        Start-Sleep -Seconds 2
    }
    Write-Host "ERROR: $Name did not become ready at $Url" -ForegroundColor Red
    return $false
}

$emulator = $null
$appium = $null
try {
    Write-Host "`n=== Starting SoundTouch emulator ===" -ForegroundColor Cyan
    $emulator = Start-Process dotnet `
        -ArgumentList "run --project `"$Root/src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj`" -c Release -- --http-port 18090 --ws-port 8080" `
        -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput "$artifacts/emulator.log" `
        -RedirectStandardError "$artifacts/emulator.err.log"
    if (-not (Wait-Http "http://127.0.0.1:18090/info" "SoundTouch emulator")) {
        if (Test-Path "$artifacts/emulator.err.log") { Get-Content "$artifacts/emulator.err.log" }
        exit 1
    }

    Write-Host "`n=== Starting Appium server ===" -ForegroundColor Cyan
    # Launch via cmd.exe so the appium.cmd shim resolves through PATHEXT
    # (Start-Process can't directly execute the bare 'appium' / 'appium.ps1' shim).
    $appium = Start-Process cmd.exe `
        -ArgumentList "/c appium --address 127.0.0.1 --port 4723 --log `"$artifacts/appium.log`"" `
        -PassThru -WindowStyle Hidden
    if (-not (Wait-Http "http://127.0.0.1:4723/status" "Appium server" 30)) {
        if (Test-Path "$artifacts/appium.log") { Get-Content "$artifacts/appium.log" }
        exit 1
    }

    # --- Run ---
    Write-Host "`n=== Running Windows UI tests ===" -ForegroundColor Cyan
    $env:UI_TEST_PLATFORM = "windows"
    dotnet test "$Root/tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj" `
        --results-directory $artifacts `
        --logger "trx;LogFileName=ui-test-results.trx"
    $testExit = $LASTEXITCODE
}
finally {
    Write-Host "`n=== Stopping services ===" -ForegroundColor Cyan
    foreach ($p in @($appium, $emulator)) {
        if ($p -and -not $p.HasExited) {
            taskkill /PID $p.Id /T /F 2>&1 | Out-Null
        }
    }
}

exit $testExit
