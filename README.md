# AfterTouch MAUI Remote

AfterTouch is a .NET MAUI app that controls a Bose SoundTouch speaker over the local
network. Targets `net10.0` — iOS, Android, MacCatalyst, Windows.

The app talks **directly to the speaker** on port `8090` (the speaker's
native XML control API) — there is no middleware service. Two
deployables only: the speaker, and the app.

## Screenshots

The layout adapts to width: a single column on phones, and a deliberate
two-column desktop/tablet layout above ~820px wide (Now Playing next to
Playback controls, presets and browse results below). The Browse page
adds a persistent source-switcher sidebar on wider screens.

### Phone (Android, portrait)

| Setup | Now Playing (top) | Now Playing (bottom) |
| --- | --- | --- |
| <img src="docs/screenshots/phone-setup.png" width="240"/> | <img src="docs/screenshots/phone-playing-top.png" width="240"/> | <img src="docs/screenshots/phone-playing-bottom.png" width="240"/> |

| Browse — TuneIn | Browse — RadioBrowser search "538" |
| --- | --- |
| <img src="docs/screenshots/phone-browse-tunein.png" width="240"/> | <img src="docs/screenshots/phone-browse-538.png" width="240"/> |

### Tablet (Android, landscape)

| Setup | Now Playing |
| --- | --- |
| <img src="docs/screenshots/tablet-setup.png" width="420"/> | <img src="docs/screenshots/tablet-playing.png" width="420"/> |

| Browse — TuneIn | Browse — RadioBrowser search "538" |
| --- | --- |
| <img src="docs/screenshots/tablet-browse-tunein.png" width="420"/> | <img src="docs/screenshots/tablet-browse-538.png" width="420"/> |

iOS, Mac Catalyst, and Windows render the same XAML — the same adaptive
breakpoint applies, so a phone-shaped window looks like the phone shots
above and a wide window looks like the tablet shots.

## Feature set

Real-time speaker sync via **WebSocket** (port 8080, `gabbo` subprotocol) —
the speaker pushes volume, now-playing, bass, and preset changes to the app
instantly. A manual **Refresh** toolbar button is still available for a full
state reload if needed.

- Setup screen — mDNS device discovery with a manual host/port fallback
- Now Playing — live updates via WebSocket, with a 📻 placeholder when the
  speaker doesn't return cover art
- Transport — ⏯ Play/Pause plus speaker standby on/off
- Volume slider (0–100) plus +/− buttons — optimistic local feedback, confirmed by WebSocket
- Six presets, with the currently-playing slot highlighted — auto-refresh on
  WebSocket update events
- Browse — TuneIn category drill-down and RadioBrowser search, on a
  two-column layout (sidebar + results) above ~780px wide
- Header status shows whether live updates are connected or reconnecting
- Refresh button + auto-refresh on appearing

## Build & run (development)

```bash
# MacCatalyst
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst /p:_RequireCodeSigning=false
open src/SoundTouch.Maui/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/SoundTouchMaui.app

# iOS simulator
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-ios -p:RuntimeIdentifier=iossimulator-arm64
xcrun simctl install booted src/SoundTouch.Maui/bin/Debug/net10.0-ios/iossimulator-arm64/SoundTouchMaui.app
xcrun simctl launch booted com.stenbrinke.aftertouchmobile

# Android (sideload — EmbedAssembliesIntoApk=true bypasses Fast Deploy)
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-android -p:EmbedAssembliesIntoApk=true
adb install -r src/SoundTouch.Maui/bin/Debug/net10.0-android/com.stenbrinke.aftertouchmobile-Signed.apk
adb shell am start -n com.stenbrinke.aftertouchmobile/crc64f469935e2d061b06.MainActivity
```

For release builds and real-device deployment, see [`RELEASE.md`](RELEASE.md).

## AI-assisted visual workflow (DevFlow)

This repo is wired for [.NET MAUI DevFlow](https://learn.microsoft.com/en-us/dotnet/maui/developer-tools/devflow/?view=net-maui-10.0), so a local AI agent can inspect the live visual tree, take screenshots, and interact with the running app instead of guessing from XAML alone.

If you start the Aspire AppHost and enable the iOS simulator or Android emulator resources, install the Microsoft DevTunnel CLI first. Those MAUI resources use Dev Tunnels for OTLP forwarding and will fail to start until `devtunnel` is installed and authenticated.

### Install instructions (Windows)

Microsoft Learn's [Create and host a tunnel](https://learn.microsoft.com/en-us/azure/developer/dev-tunnels/get-started?tabs=windows) guide recommends installing the CLI with Windows Package Manager:

```powershell
winget install Microsoft.devtunnel
devtunnel user login
```

If you choose the direct-download `devtunnel.exe` option from the Microsoft Learn page instead of `winget`, add the directory containing `devtunnel.exe` to `PATH` and restart your terminal before running `aspire start`.

```bash
# Restore the repo-local MAUI CLI tool manifest
dotnet tool restore

# Start the app in Debug (Mac Catalyst is the easiest local target)
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst /p:_RequireCodeSigning=false
open src/SoundTouch.Maui/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/SoundTouchMaui.app

# Confirm the running agent is visible
dotnet maui devflow list

# Start the MCP server used by AI agents
dotnet maui devflow mcp
```

- `.mcp.json` already includes the `maui-devflow` MCP server and the Microsoft Learn MCP server.
- The Aspire AppHost also defines iOS simulator and Android emulator resources that use `devtunnel` for OTLP forwarding; on Windows install it with `winget install Microsoft.devtunnel`, then run `devtunnel user login`.
- The DevFlow agent is registered only in `DEBUG` builds.
- The main Setup, Player, and Browse screens expose stable `AutomationId` values for the primary controls so AI agents can interact with the UI reliably.
- Per the current DevFlow docs, the best-supported local targets are **Mac Catalyst** and **iOS Simulator**. Android and Windows support are still in progress.
- GitHub Copilot cloud agents can restore the local tool manifest and repository skills, but live DevFlow "eyes" still require a locally running MAUI app or simulator.

## Project layout

```
SoundTouchMaui/
├── dotnet-tools.json        # Repo-local Microsoft.Maui.Cli tool manifest
├── src/
│   ├── SoundTouch/           # Git submodule for gesellix/Bose-SoundTouch
│   └── SoundTouch.Maui/
│       ├── App.xaml(.cs)     # App bootstrap, theme restore, desktop window sizing
│       ├── AppShell.xaml(.cs)# Shell root + routes for setup, player, browse, about
│       ├── MauiProgram.cs    # DI registrations, HttpClient setup, logging
│       ├── Pages/            # Setup, Main, Browse, About XAML + code-behind
│       ├── ViewModels/       # MVVM state/commands for each page
│       ├── Services/
│       │   ├── SoundTouchClient.cs # HTTP + XML wrapper for the speaker's :8090 API
│       │   ├── SoundTouchWebSocket.cs # WebSocket client for speaker push updates on :8080
│       │   ├── BrowseService.cs    # TuneIn + RadioBrowser browsing/search
│       │   ├── DiscoveryService.cs # mDNS speaker discovery on the local network
│       │   ├── SettingsService.cs  # Preferences-backed host, port, theme persistence
│       │   └── IDialogService.cs   # Platform dialog abstraction used by view models
│       ├── Models/           # XmlSerializer DTOs for speaker XML + browse models
│       ├── Converters/       # XAML value converters
│       ├── Platforms/        # iOS, Android, MacCatalyst, Windows configs
│       └── Resources/        # App icon, splash, fonts, images, raw assets
├── tests/SoundTouchMaui.Tests/ # Serialization and browse-model tests
└── docs/screenshots/         # README screenshots
```

## Platform configuration

- **iOS** (`src/SoundTouch.Maui/Platforms/iOS/Info.plist`) — `NSAppTransportSecurity.NSAllowsArbitraryLoads=true`
  plus `NSLocalNetworkUsageDescription` for the iOS 14+ local-network privacy prompt.
- **Android** (`src/SoundTouch.Maui/Platforms/Android/AndroidManifest.xml`) —
  `android:usesCleartextTraffic="true"` and a `network_security_config` allowing
  cleartext to all hosts (the speaker only speaks HTTP).
- **MacCatalyst** (`src/SoundTouch.Maui/Platforms/MacCatalyst/Info.plist`) — same ATS exception as
  iOS; `Entitlements.plist` grants both `com.apple.security.network.client` and
  `com.apple.security.network.server` so DevFlow can expose its localhost agent.

## Why direct-to-speaker

The upstream Bose-SoundTouch repo, vendored here as the `src/SoundTouch`
submodule, also ships `soundtouch-web` (a Go web UI) and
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
