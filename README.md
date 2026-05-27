# AfterTouch MAUI Remote

AfterTouch is a .NET MAUI app that controls a Bose SoundTouch speaker over the local
network. Targets `net10.0` — iOS, Android, MacCatalyst, Windows.

The app talks **directly to the speaker** on port `8090` (the speaker's
native XML control API) — there is no middleware service. Two
deployables only: the speaker, and the app.

## Screenshots

| Platform | Setup screen | Player screen | Browse screen |
| --- | --- | --- | --- |
| **Android** | <img src="docs/screenshots/android-setup.png" width="240"/> | <img src="docs/screenshots/android-main.png" width="240"/> | <img src="docs/screenshots/android-browse.png" width="240"/> |
| **iOS** | Similar to Android | Similar to Android | Similar to Android |
| **MacCatalyst** | Similar to Android | Similar to Android | Similar to Android |
| **Windows** | Similar to Android | Similar to Android | Similar to Android |

## Feature set

Real-time speaker sync via **WebSocket** (port 8080, `gabbo` subprotocol) —
the speaker pushes volume, now-playing, bass, and preset changes to the app
instantly. A manual **Refresh** toolbar button is still available for a full
state reload if needed.

- Setup screen — Device discovery with manual host/port entry fallback
- Now Playing (real-time via WebSocket)
- Transport — ⏮ ⏯ ⏭ Mute
- Volume slider (0–100) — updates instantly via WebSocket push
- Volume +/− buttons — optimistic update, confirmed by WebSocket
- Bass slider — range read live from `/bassCapabilities`; labels show the
  cut/full extremes because the Bose convention runs −9 (cut) → 0 (full).
- Six presets, auto-loaded from the speaker (auto-refresh on WebSocket preset event)
- Refresh button + auto-refresh on appearing

## Build & run (development)

```bash
# MacCatalyst
dotnet build -f net10.0-maccatalyst /p:_RequireCodeSigning=false
open bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/SoundTouchMaui.app

# iOS simulator
dotnet build -f net10.0-ios -p:RuntimeIdentifier=iossimulator-arm64
xcrun simctl install booted bin/Debug/net10.0-ios/iossimulator-arm64/SoundTouchMaui.app
xcrun simctl launch booted com.stenbrinke.aftertouchmobile

# Android (sideload — EmbedAssembliesIntoApk=true bypasses Fast Deploy)
dotnet build -f net10.0-android -p:EmbedAssembliesIntoApk=true
adb install -r bin/Debug/net10.0-android/com.stenbrinke.aftertouchmobile-Signed.apk
adb shell am start -n com.stenbrinke.aftertouchmobile/crc64f469935e2d061b06.MainActivity
```

For release builds and real-device deployment, see [`RELEASE.md`](RELEASE.md).

## Project layout

```
SoundTouchMaui/
├── App.xaml(.cs)             # App bootstrap, theme restore, desktop window sizing
├── AppShell.xaml(.cs)        # Shell root + routes for setup, player, browse, about
├── MauiProgram.cs            # DI registrations, HttpClient setup, logging
├── Pages/                    # Setup, Main, Browse, About XAML + code-behind
├── ViewModels/               # MVVM state/commands for each page
├── Services/
│   ├── SoundTouchClient.cs   # HTTP + XML wrapper for the speaker's :8090 API
│   ├── SoundTouchWebSocket.cs# WebSocket client for real-time push from :8080 (gabbo)
│   ├── BrowseService.cs      # TuneIn + RadioBrowser browsing/search
│   ├── DiscoveryService.cs   # mDNS speaker discovery on the local network
│   ├── SettingsService.cs    # Preferences-backed host, port, theme persistence
│   └── IDialogService.cs     # Platform dialog abstraction used by view models
├── Models/                   # XmlSerializer DTOs for speaker XML + browse models
├── Converters/               # XAML value converters
├── Platforms/                # iOS, Android, MacCatalyst, Windows configs
├── Resources/                # App icon, splash, fonts, images, raw assets
├── SoundTouchMaui.Tests/     # Serialization and browse-model tests
└── docs/screenshots/         # README screenshots
```

## Platform configuration

- **iOS** (`Platforms/iOS/Info.plist`) — `NSAppTransportSecurity.NSAllowsArbitraryLoads=true`
  plus `NSLocalNetworkUsageDescription` for the iOS 14+ local-network privacy prompt.
- **Android** (`Platforms/Android/AndroidManifest.xml`) —
  `android:usesCleartextTraffic="true"` and a `network_security_config` allowing
  cleartext to all hosts (the speaker only speaks HTTP).
- **MacCatalyst** (`Platforms/MacCatalyst/Info.plist`) — same ATS exception as
  iOS; `Entitlements.plist` already grants `com.apple.security.network.client`.

## Why direct-to-speaker

The upstream Bose-SoundTouch repo also ships `soundtouch-web` (a Go web UI) and
`soundtouch-service` (a cloud emulator). Neither is required by this app — the
SoundTouch firmware natively exposes the same XML API on `:8090` that those Go
tools use internally, plus a WebSocket endpoint on `:8080` (subprotocol `gabbo`)
that pushes state changes in real-time. Keeping the app a single deployable that
hits `:8090` + `:8080` matches the constraint of only two moving parts (speaker + app).

## Credits

- App icon (braille S+T): adapted from
  [`gesellix/Bose-SoundTouch/media/favicon-braille.svg`](https://github.com/gesellix/Bose-SoundTouch/blob/main/media/favicon-braille.svg).
- "SoundTouch" and "Bose" are registered trademarks of Bose Corporation. This
  is an unofficial, community-built remote and is not affiliated with Bose.
