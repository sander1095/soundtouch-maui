# SoundTouch MAUI Remote

A .NET MAUI app that controls a Bose SoundTouch speaker over the local
network. Targets net10.0 — iOS, Android, MacCatalyst, Windows.

The app talks **directly to the speaker** on port `8090` (the speaker's
native XML control API) — there is no middleware service. Two
deployables only: the speaker, and the app.

## Feature set

Mirrors `soundtouch-web` minus WebSockets — refresh is manual via the
**Refresh** toolbar button.

- Setup screen (Host + Port, defaults `192.168.178.31:8090`)
- Now Playing display (source, station, track, artist, album)
- Transport: ⏮ ⏯ ⏭ Mute Power
- Volume slider (0–100)
- Bass slider (range read from `/bassCapabilities`)
- Six presets (auto-loaded from the speaker)
- Source list (only sources reporting `READY`)
- Refresh button + auto-refresh on appearing

## Build & run

```bash
# MacCatalyst
dotnet build -f net10.0-maccatalyst /p:_RequireCodeSigning=false
open bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/SoundTouchMaui.app

# iOS simulator
dotnet build -f net10.0-ios -p:RuntimeIdentifier=iossimulator-arm64
xcrun simctl install booted bin/Debug/net10.0-ios/iossimulator-arm64/SoundTouchMaui.app
xcrun simctl launch booted com.companyname.soundtouchmaui

# Android (must use EmbedAssembliesIntoApk=true when sideloading the APK)
dotnet build -f net10.0-android -p:EmbedAssembliesIntoApk=true
adb install -r bin/Debug/net10.0-android/com.companyname.soundtouchmaui-Signed.apk
adb shell am start -n com.companyname.soundtouchmaui/crc64f469935e2d061b06.MainActivity
```

## Project layout

```
SoundTouchMaui/
├── Pages/                  # SetupPage, MainPage XAML + code-behind
├── ViewModels/             # SetupViewModel, MainViewModel (CommunityToolkit.Mvvm)
├── Services/
│   ├── SoundTouchClient.cs # HTTP + XML wrapper for the speaker's :8090 API
│   └── SettingsService.cs  # Preferences-backed host/port persistence
├── Models/                 # XmlSerializer DTOs matching the speaker's XML
└── Converters/             # XAML value converters
```

## Platform configuration

- **iOS** (`Platforms/iOS/Info.plist`) — `NSAppTransportSecurity.NSAllowsArbitraryLoads=true` plus `NSLocalNetworkUsageDescription` for the iOS 14+ local-network privacy prompt.
- **Android** (`Platforms/Android/AndroidManifest.xml`) — `android:usesCleartextTraffic="true"` + `networkSecurityConfig` allowing cleartext to all hosts (the speaker only speaks HTTP).
- **MacCatalyst** (`Platforms/MacCatalyst/Info.plist`) — same ATS exception as iOS; `Entitlements.plist` already has `com.apple.security.network.client=true`.

## Why direct-to-speaker

The repo also ships `soundtouch-web` (a Go web UI) and `soundtouch-service`
(the cloud emulator). Neither is required by this app — the SoundTouch 20
firmware natively exposes the same XML API on `:8090` that the Go tools
use internally. Keeping the app a single deployable that hits `:8090`
matches the user's constraint of only two moving parts.
