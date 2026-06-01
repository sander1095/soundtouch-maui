# SoundTouch Emulator

A lightweight ASP.NET Core app that emulates the Bose SoundTouch speaker's local
control API. Use it during development and in CI to avoid needing a physical speaker.

## What it emulates

| Protocol     | Port (default) | Description |
|--------------|----------------|-------------|
| HTTP XML API | 8090           | All GET/POST endpoints the MAUI app uses (`/info`, `/now_playing`, `/volume`, `/key`, `/select`, etc.) |
| WebSocket    | 8080           | Real-time `<updates>` push with `gabbo` subprotocol — same as the real speaker |

The emulator is **stateful**: volume changes persist, presets can be stored and
recalled, play/pause toggles work, and every mutation broadcasts a WebSocket
update to connected clients.

> **Heads up — the MAUI app hardcodes the WebSocket port to 8080.**
> See `src/SoundTouch.Maui/Services/SoundTouchWebSocket.cs`. You can move the HTTP
> port freely (the manual-connect dialog lets you pick any port), but if you want
> live updates to reach the app you must run the emulator with `--ws-port 8080`.

## Running standalone

```bash
dotnet run --project src/SoundTouchMaui.Emulator
```

Override ports with environment variables or CLI args:

```bash
# Environment variables
EMULATOR_HTTP_PORT=18090 EMULATOR_WS_PORT=8080 dotnet run --project src/SoundTouchMaui.Emulator

# CLI arguments
dotnet run --project src/SoundTouchMaui.Emulator -- --http-port 18090 --ws-port 8080
```

## Running via Aspire AppHost

The emulator is registered in the Aspire AppHost as `soundtouch-emulator`.
When you launch the AppHost, the emulator starts automatically and is visible
in the Aspire dashboard alongside the Go services and MAUI app.

```bash
dotnet run --project src/SoundTouchMaui.AppHost
```

## Connecting the MAUI app

On the MAUI app's Setup page, use **Manual connect** with:

- **Host:** `localhost` (or `127.0.0.1`)
- **Port:** `8090` (or whatever HTTP port you configured)

The app will call `GET /info` to verify the connection, then navigate to the
main player page where you can interact with the emulated speaker.

## OpenAPI

When running in Development mode, the API spec is available at:

```
GET /openapi/v1.json
```

## Supported endpoints

### GET (returns XML)

| Endpoint            | Description |
|---------------------|-------------|
| `/info`             | Speaker identity, firmware, network info |
| `/now_playing`      | Current playback state |
| `/volume`           | Volume level + mute state |
| `/bass`             | Bass level |
| `/bassCapabilities` | Bass min/max/default |
| `/presets`          | 6 preset slots |
| `/sources`          | Available input sources |
| `/recents`          | Recently played items |

### POST (accepts XML, returns 200 OK)

| Endpoint       | Body                                            | Effect |
|----------------|-------------------------------------------------|--------|
| `/key`         | `<key state="press" sender="Gabbo">PLAY</key>`  | Transport, volume, preset keys |
| `/volume`      | `<volume>50</volume>`                           | Set volume 0-100 |
| `/bass`        | `<bass>-3</bass>`                               | Set bass -9 to 0 |
| `/select`      | `<ContentItem source="..." ...>`                | Play a content item |
| `/storePreset` | `<preset id="1"><ContentItem ...>`              | Save to preset slot |

### WebSocket

Connect to `ws://localhost:8080/` with subprotocol `gabbo`. The emulator pushes
`<updates>` messages whenever state changes — same format as the real speaker.

## Use in UI tests

The UI test project (`tests/SoundTouchMaui.UITests`) spins this emulator up
automatically as part of its xUnit collection fixture. The emulator's
deterministic behavior (no network latency, no real audio) makes the tests fast
and reliable.

- Default ports used by the UI tests: HTTP `18090`, WebSocket `8080`.
- The fixture also exposes a `ResetSpeakerStateAsync()` helper that returns the
  emulator to STANDBY + volume `1` before each test, so a failing test cannot
  leak state into the next one — and a wrong configuration accidentally pointed
  at a real speaker would only ever play near-silently.

See [`CONTRIBUTING.md`](../../CONTRIBUTING.md) at the repo root for end-to-end
setup instructions covering Appium, the mac2 driver, and running the UI tests.

## Initial state

| Property       | Value         |
|----------------|---------------|
| Device name    | Emulator Speaker |
| Device id      | EMULATOR001   |
| Volume         | 30 (target = actual) |
| Bass           | 0 (range -9..0) |
| Power          | STANDBY       |
| Preset 1       | Radio 538 (TuneIn) |
| Preset 2       | BBC Radio 1 (TuneIn) |
| Presets 3-6    | Empty         |
| Sources        | AUX, BLUETOOTH, TUNEIN |
