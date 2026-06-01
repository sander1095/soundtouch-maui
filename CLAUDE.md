# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

### Build

```bash
# Mac Catalyst (primary dev target; also what the UI tests use)
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst /p:_RequireCodeSigning=false
open src/SoundTouch.Maui/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/AfterTouch.app

# iOS simulator
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-ios -p:RuntimeIdentifier=iossimulator-arm64

# Android (EmbedAssembliesIntoApk bypasses Fast Deploy for sideloading)
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-android -p:EmbedAssembliesIntoApk=true

# Speaker emulator (HTTP :8090, WebSocket :8080 — matches real speaker defaults)
dotnet run --project src/SoundTouchMaui.Emulator
```

### Tests

```bash
# Unit tests (fast, runs on any OS)
dotnet test tests/SoundTouchMaui.Tests

# Single unit test
dotnet test tests/SoundTouchMaui.Tests --filter "FullyQualifiedName~TestClassName.MethodName"

# UI tests (requires Mac + pre-built app bundle + Appium; see CONTRIBUTING.md §5b)
dotnet test tests/SoundTouchMaui.UITests
```

### Formatting

```bash
dotnet tool restore          # restore csharpier + husky (done automatically on MAUI build)
dotnet csharpier format .    # reformat all .cs files
dotnet csharpier check .     # check without modifying (same check CI runs)
```

The pre-commit hook runs `csharpier check` on staged .cs files automatically after `dotnet husky install`.  
`src/SoundTouchMaui.Emulator.Client/` is excluded from formatting (auto-generated OpenAPI client).

## Architecture

**AfterTouch** is a single-codebase .NET MAUI app that controls a Bose SoundTouch speaker. There is no middleware — the app talks directly to the speaker on `:8090` (HTTP XML API) and `:8080` (WebSocket, `gabbo` subprotocol for real-time push updates).

### Project map

| Project | Role |
|---|---|
| `src/SoundTouch.Maui` | The MAUI app (all platforms) |
| `src/SoundTouchMaui.Emulator` | ASP.NET Core speaker emulator — HTTP + WebSocket |
| `src/SoundTouchMaui.Emulator.Client` | NSwag-generated OpenAPI client for the emulator (consumed by UI tests) |
| `src/SoundTouchMaui.AppHost` | Aspire AppHost for local multi-service orchestration |
| `src/SoundTouchMaui.ServiceDefaults` | Aspire shared service config (OTEL, resilience) |
| `tests/SoundTouchMaui.Tests` | Unit tests: XML models, browse filtering, client logic |
| `tests/SoundTouchMaui.UITests` | Appium `mac2` end-to-end tests against Mac Catalyst |

### MAUI app internals (`src/SoundTouch.Maui`)

Shell navigation with two pages plus a flyout-less AppShell:

- **SetupPage / SetupViewModel** — mDNS discovery + manual host/port entry. Connects by calling `SoundTouchClient.GetInfoAsync()` to probe the speaker, then saves the host/port to `SettingsService`. Auto-navigates to MainPage on success.
- **MainPage / MainViewModel** — all playback control. Sources state from `SoundTouchClient` (HTTP polling via `RefreshAsync`) and `SoundTouchWebSocket` (real-time push). `SafeAsync` is the guard method for any command that modifies speaker state — it sets `IsBusy=true`, calls the action, then calls `RefreshAsync`.
- **BrowsePage / BrowseViewModel** — TuneIn category drill-down and RadioBrowser search. Playback is triggered via `SoundTouchClient.SelectContentItemAsync`.
- **AboutPage / AboutViewModel** — app info + theme picker.

Key services in `src/SoundTouch.Maui/Services/`:
- `SoundTouchClient` — typed HTTP client for the speaker's XML REST API. All requests go through this.
- `SoundTouchWebSocket` — connects to `ws://{host}:8080` with the `gabbo` subprotocol. Fires events (`NowPlayingUpdated`, `VolumeUpdated`, etc.) consumed by MainViewModel.
- `DiscoveryService` — Zeroconf/mDNS scan for `_soundtouch._tcp.local.`.
- `SettingsService` — static thin wrapper over `Preferences` for host, port, and theme.
- `BrowseService` — TuneIn OPML navigation + RadioBrowser search; applies codec and HLS filtering before returning results.

### Emulator (`src/SoundTouchMaui.Emulator`)

Stateful in-memory emulator that mirrors the real speaker's HTTP + WebSocket API. `SpeakerState` holds the entire speaker state and is mutated by HTTP handlers; every mutation broadcasts a WebSocket update to all connected clients. The UI tests always run against this emulator, never a real device.

### UI tests (`tests/SoundTouchMaui.UITests`)

xUnit collection fixtures bring up the full stack: `EmulatorFixture` starts the emulator on port 18090, `AppFixture` launches the Mac Catalyst app via Appium mac2. Key patterns:
- **`SafeAsync` / `IsBusy` race** — `MainViewModel.SafeAsync` returns early when `IsBusy=true`. Always call `WaitForMissingElementAsync("MainBusyIndicator")` before any button click that goes through `SafeAsync` to prevent silent dropped clicks.
- **Mac Catalyst hidden views** — `IsVisible=false` views can remain in the accessibility tree. Use `UiTestHelpers.IsDisplayed(driver, id)` (checks `element.Displayed`) rather than `HasElement` when you need to know if a view is actually on-screen.
- Volume buttons send `VOLUME_UP`/`VOLUME_DOWN` keys; the emulator increments by 5, not 1. Test with `> before` / `< afterUp`, not `== before ± 1`.

## CI / CD

| Workflow | Trigger | Jobs |
|---|---|---|
| `ci.yml` | PRs + pushes to `main` | `format`, `unit-tests`, `ui-tests` |
| `release.yml` | Push to `main` | `test`, `build-android`, `build-windows` (iOS/macOS commented — needs Apple signing, see [#41](https://github.com/sander1095/soundtouch-maui/issues/41)) |
| `publish-stores.yml` | Manual dispatch or `v*` tag | `publish-android` → Play Store (iOS/macOS/Windows commented) |

To block PR merges, add `CI / Format check (CSharpier)`, `CI / Unit tests`, and `CI / UI tests (Mac Catalyst + Appium)` as required status checks in branch protection.

## Conventions

- **AutomationId** — all primary interactive controls need an `AutomationId` (`SetupConnectButton`, `MainPlayPauseButton`, etc.). UI tests find elements by this ID. Adding a control without one breaks the test contract.
- **SemanticProperties.Description** — add to every new interactive control; the DevFlow agent uses it for visual tree inspection.
- **Never talk to a real speaker in tests** — `EmulatorFixture` exists for this reason. Even volume changes at level 1 can be audible; `EmulatorFixture.ResetSpeakerStateAsync()` always resets to volume 1 + STANDBY before each test.
