# ADR 0004: UI testing with Appium and speaker emulator

- **Status:** Accepted
- **Date:** 2026-05-29

## Context

The MAUI app controls a physical Bose SoundTouch speaker over the local network. As the UI grows (redesign, browse, radio browser, presets), we need confidence that UI changes don't break existing flows. Manual testing against a real speaker is slow, unreliable (network latency, mDNS flakiness), and impossible in CI.

We need:
1. A way to run UI tests without a physical speaker
2. Tests that exercise the real app binary (not just unit-testing ViewModels)
3. CI integration that catches regressions on every PR

## Decision

### Speaker Emulator (`src/SoundTouchMaui.Emulator`)

A custom ASP.NET Core minimal API that implements the SoundTouch HTTP XML API (port 8090) and WebSocket push interface (port 8080, `gabbo` subprotocol). It is stateful — volume changes, preset storage, play/pause, and power toggle all persist and broadcast WebSocket updates.

We chose a custom emulator over alternatives:
- **Dev Proxy / WireMock** — JSON-focused tooling; the SoundTouch API is entirely XML. No built-in WebSocket support with custom subprotocols.
- **OpenAPI mock servers** — Cannot model stateful behavior (volume changes persisting, preset recall updating now_playing).
- **Recording/replay proxies** — Fragile against state-dependent flows where the same endpoint returns different XML depending on prior commands.

The emulator is also useful during local development via the Aspire AppHost, so developers without a physical speaker can work on the app.

### UI Test Framework: Appium + Mac Catalyst

- **Appium** with the `mac2` driver automates Mac Catalyst apps via XCUITest under the hood
- Tests use `AutomationId` attributes already present in XAML (e.g., `SetupConnectButton`, `MainPlayPauseButton`, `MainVolumeSlider`)
- **xUnit** as the test runner, consistent with the existing unit test project
- Tests run against a pre-built `.app` bundle — no simulator boot time

### CI: GitHub Actions on `macos-15`

The workflow runs on macOS runners (which have Xcode) because Mac Catalyst apps require the Apple toolchain. The emulator starts in the background, the app is built, and Appium drives the UI.

## Consequences

### Positive

- Every PR gets automated UI regression checks
- Developers without a speaker can iterate on UI with the emulator
- The emulator's OpenAPI spec (`/openapi/v1.json`) documents the speaker API
- Tests exercise the full stack: XAML → ViewModel → Service → HTTP → Emulator

### Negative

- macOS CI runners are slower and more expensive than Linux
- Appium + mac2 driver can be brittle with timing; tests need explicit waits
- The emulator must be kept in sync when new speaker API endpoints are used

### Mitigations

- Unit tests run on fast Linux runners; UI tests only on macOS
- Test fixtures use polling with timeouts rather than fixed delays
- The emulator lives in the same repo, making it easy to update alongside new features
