# SoundTouch MAUI Remote

A .NET MAUI app that controls a Bose SoundTouch speaker over the local
network. Targets `net10.0` — iOS, Android, MacCatalyst, Windows.

The app talks **directly to the speaker** on port `8090` (the speaker's
native XML control API) — there is no middleware service. Two
deployables only: the speaker, and the app.

## Screenshots

| Platform | Setup screen | Player screen |
| --- | --- | --- |
| **Android** | <img src="docs/screenshots/android-setup.png" width="240"/> | <img src="docs/screenshots/android-main.png" width="240"/> |
| **iOS** | <img src="docs/screenshots/ios-setup.png" width="240"/> | <img src="docs/screenshots/ios-main.png" width="240"/> |
| **MacCatalyst** | <img src="docs/screenshots/maccatalyst-setup.png" width="240"/> | <img src="docs/screenshots/maccatalyst-main.png" width="240"/> |

> Windows is a configured target but not pictured — `net10.0-windows10.0.19041.0`
> builds require a Windows host. The XAML layout is identical to MacCatalyst.

The player screen scrolls; below the fold are **Recents**, **Presets** (with
current preset highlight), and **Sources** (with current source highlight).
Android example:

<img src="docs/screenshots/android-main-bottom.png" width="280"/>

Capture notes (chrome-free/window-only):

- Android: `adb exec-out screencap -p > docs/screenshots/android-*.png`
- iOS simulator: `xcrun simctl io booted screenshot docs/screenshots/ios-*.png`
- MacCatalyst: capture then crop to app-window bounds only (no desktop
  background), e.g. `sips --cropToHeightWidth ...` on macOS

## Feature set

Mirrors `soundtouch-web` minus WebSockets — refresh is manual via the
**Refresh** toolbar button (and on-appearing).

- Setup screen — device discovery + one-tap connect, plus manual Host + Port
  (defaults `192.168.178.31:8090`)
- Dismissable status/error banners on setup, player, and browse screens
- Now Playing — source, station, track, artist, album, art
- Transport — ⏮ ⏯ ⏭ mute-state toggle + power
- Volume controls — slider (0–100) plus dedicated `−`/`+` buttons
- Bass slider — range read live from `/bassCapabilities`; labels show the
  cut/full extremes because the Bose convention runs −9 (cut) → 0 (full),
  not the more familiar −N…+N
- Recents rail — de-duped recently played items with one-tap replay
- Six presets, auto-loaded from the speaker, with current-item highlight and
  save-to-preset flow
- Source list — only sources reporting `READY`, with current source highlight
- Browse page (TuneIn + RadioBrowser) with search and hierarchical navigation
- About page with app/version info, credits, and theme override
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
├── Pages/                  # SetupPage, MainPage XAML + code-behind
├── ViewModels/             # SetupViewModel, MainViewModel (CommunityToolkit.Mvvm)
├── Services/
│   ├── SoundTouchClient.cs # HTTP + XML wrapper for the speaker's :8090 API
│   └── SettingsService.cs  # Preferences-backed host/port persistence
├── Models/                 # XmlSerializer DTOs matching the speaker's XML
├── Converters/             # XAML value converters
└── Platforms/              # iOS, Android, MacCatalyst, Windows configs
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
tools use internally. Keeping the app a single deployable that hits `:8090`
matches the constraint of only two moving parts (speaker + app).

## Credits

- App icon (braille S+T): adapted from
  [`gesellix/Bose-SoundTouch/media/favicon-braille.svg`](https://github.com/gesellix/Bose-SoundTouch/blob/main/media/favicon-braille.svg).
- "SoundTouch" and "Bose" are registered trademarks of Bose Corporation. This
  is an unofficial, community-built remote and is not affiliated with Bose.
