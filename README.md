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

## Getting started

For development setup, building, running, and testing the app, see
[`CONTRIBUTING.md`](CONTRIBUTING.md). It covers prerequisites, all platform
build commands, the speaker emulator, and the Appium-based UI tests.

For release builds and real-device deployment, see [`RELEASE.md`](RELEASE.md).

If you just want to try the app without owning a Bose SoundTouch speaker, the
included emulator is the fastest path:
[`src/SoundTouchMaui.Emulator/README.md`](src/SoundTouchMaui.Emulator/README.md).

## Project layout

```
SoundTouchMaui/
├── dotnet-tools.json        # Repo-local Microsoft.Maui.Cli tool manifest
├── src/
│   ├── SoundTouch/                     # Git submodule for gesellix/Bose-SoundTouch
│   ├── SoundTouch.Maui/                # The MAUI app
│   ├── SoundTouchMaui.Emulator/        # ASP.NET Core speaker emulator (HTTP + WS)
│   ├── SoundTouchMaui.Emulator.Client/ # Generated OpenAPI client
│   ├── SoundTouchMaui.AppHost/         # Aspire AppHost
│   └── SoundTouchMaui.ServiceDefaults/ # Aspire shared service defaults
├── tests/
│   ├── SoundTouchMaui.Tests/    # XML / browse-model unit tests
│   └── SoundTouchMaui.UITests/  # Appium-driven Mac Catalyst UI tests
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
