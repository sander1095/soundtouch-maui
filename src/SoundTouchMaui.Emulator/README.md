# SoundTouch Emulator

A lightweight ASP.NET Core app that emulates the Bose SoundTouch speaker's local
control API. Use it during development and in CI to avoid needing a physical speaker.

## What it emulates

| Protocol | Port (default) | Description |
|----------|---------------|-------------|
| HTTP XML API | 8090 | All GET/POST endpoints the MAUI app uses (`/info`, `/now_playing`, `/volume`, `/key`, `/select`, etc.) |
| WebSocket | 8080 | Real-time `<updates>` push with `gabbo` subprotocol — same as the real speaker |

The emulator is **stateful**: volume changes persist, presets can be stored and
recalled, play/pause toggles work, and every mutation broadcasts a WebSocket
update to connected clients.

## Running standalone

```bash
dotnet run --project src/SoundTouchMaui.Emulator
```

Override ports with environment variables or CLI args:

```bash
# Environment variables
EMULATOR_HTTP_PORT=9090 EMULATOR_WS_PORT=9080 dotnet run --project src/SoundTouchMaui.Emulator

# CLI arguments
dotnet run --project src/SoundTouchMaui.Emulator -- --http-port 9090 --ws-port 9080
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
- **Port:** `8090` (or whatever you configured)

The app will call `GET /info` to verify the connection, then navigate to the
main player page where you can interact with the emulated speaker.

## OpenAPI

When running in Development mode, the API spec is available at:

```
GET /openapi/v1.json
```

## Supported endpoints

### GET (returns XML)

| Endpoint | Description |
|----------|-------------|
| `/info` | Speaker identity, firmware, network info |
| `/now_playing` | Current playback state |
| `/volume` | Volume level + mute state |
| `/bass` | Bass level |
| `/bassCapabilities` | Bass min/max/default |
| `/presets` | 6 preset slots |
| `/sources` | Available input sources |
| `/recents` | Recently played items |

### POST (accepts XML, returns 200 OK)

| Endpoint | Body | Effect |
|----------|------|--------|
| `/key` | `<key state="press" sender="Gabbo">PLAY</key>` | Transport, volume, preset keys |
| `/volume` | `<volume>50</volume>` | Set volume 0-100 |
| `/bass` | `<bass>-3</bass>` | Set bass -9 to 0 |
| `/select` | `<ContentItem source="..." ...>` | Play a content item |
| `/storePreset` | `<preset id="1"><ContentItem ...>` | Save to preset slot |

### WebSocket

Connect to `ws://localhost:8080/` with subprotocol `gabbo`. The emulator pushes
`<updates>` messages whenever state changes — same format as the real speaker.

## Use in UI tests

The emulator is designed for automated testing:

1. Start the emulator on a known port
2. Build and launch the MAUI app (Mac Catalyst)
3. Use Appium to interact with the app's Setup page → Manual connect → localhost
4. Verify UI state reflects emulator state changes

The emulator's deterministic behavior (no network latency, no real audio)
makes tests fast and reliable.
