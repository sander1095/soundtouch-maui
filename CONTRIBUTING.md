# Contributing

Thanks for taking the time to look at AfterTouch. This guide walks through
everything you need to clone, build, run, and test the app locally.

For shipping real builds to phones and the App Store, see
[`RELEASE.md`](RELEASE.md). For the speaker emulator itself,
see [`src/SoundTouchMaui.Emulator/README.md`](src/SoundTouchMaui.Emulator/README.md).

---

## 1. Prerequisites

| Tool                  | Version            | How to install / verify |
|-----------------------|--------------------|--------------------------|
| .NET SDK              | 10.0 or newer      | `dotnet --version` |
| MAUI workload         | Matching .NET 10   | `dotnet workload install maui` |
| Xcode                 | Latest (for Mac Catalyst / iOS) | Mac App Store, then `sudo xcodebuild -license accept` |
| Android SDK + JDK 17+ | (only for Android targets) | `ANDROID_HOME` set; `adb` on PATH |
| Node.js               | 20 or newer (for UI tests) | `node --version` |
| Appium                | 2.x (for UI tests) | `npm install -g appium` |
| Appium mac2 driver    | latest             | `appium driver install mac2` |
| Microsoft DevTunnel CLI | latest (for Aspire-hosted iOS/Android MAUI resources) | Windows: `winget install Microsoft.devtunnel`, then `devtunnel user login` |

Verify the .NET toolchain after install:

```bash
dotnet --info
dotnet workload list
```

> Aspire workflows (AppHost, dashboard) require the `aspire` global tool —
> install it with `dotnet tool install -g Aspire.Cli`. Day-to-day app work
> does not need it.
>
> If you start the Aspire AppHost and want the iOS simulator or Android emulator
> resources to start cleanly, install and authenticate the Microsoft DevTunnel
> CLI first. On Windows, use `winget install Microsoft.devtunnel` and then
> `devtunnel user login`.

---

## 2. Clone the repo

```bash
git clone --recurse-submodules https://github.com/sander1095/soundtouch-maui.git
cd soundtouch-maui
```

The submodule under `src/SoundTouch` is the upstream gesellix/Bose-SoundTouch
project, vendored for reference. If you forgot `--recurse-submodules`:

```bash
git submodule update --init --recursive
```

Restore the repo-local MAUI CLI tool manifest:

```bash
dotnet tool restore
```

---

## 3. Build & run the app

The app targets several platforms — pick the one you're working on.

```bash
# Mac Catalyst (the easiest local target; also the one the UI tests use)
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst /p:_RequireCodeSigning=false
open src/SoundTouch.Maui/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/AfterTouch.app

# iOS simulator
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-ios -p:RuntimeIdentifier=iossimulator-arm64
xcrun simctl install booted src/SoundTouch.Maui/bin/Debug/net10.0-ios/iossimulator-arm64/SoundTouchMaui.app
xcrun simctl launch booted com.stenbrinke.aftertouchmobile

# Android (sideload — EmbedAssembliesIntoApk=true bypasses Fast Deploy)
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-android -p:EmbedAssembliesIntoApk=true
adb install -r src/SoundTouch.Maui/bin/Debug/net10.0-android/com.stenbrinke.aftertouchmobile-Signed.apk
adb shell am start -n com.stenbrinke.aftertouchmobile/crc64f469935e2d061b06.MainActivity

# Windows (WinUI 3)
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-windows10.0.19041.0
dotnet run --project src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-windows10.0.19041.0
```

The `.app` bundle name reflects the project's `ApplicationTitle`
(`AfterTouch`), not the project file name. iOS and Android bundles are
named after the project (`SoundTouchMaui.app`, `*-Signed.apk`).

---

## 4. Run without a physical speaker — the emulator

There's a stateful HTTP + WebSocket emulator at
`src/SoundTouchMaui.Emulator`. It implements every endpoint the app uses,
broadcasts WebSocket updates on state changes, and starts fast. Full details
live in the [emulator README](src/SoundTouchMaui.Emulator/README.md).

Quick start:

```bash
# HTTP on 8090, WebSocket on 8080 (matches the real speaker's defaults)
dotnet run --project src/SoundTouchMaui.Emulator
```

Then in the app:

1. Open the Setup page → **Show manual connect**
2. Host: `127.0.0.1`
3. Port: `8090`
4. Tap **Connect**

> **WebSocket port is hardcoded to 8080 in the app.** You can move the
> HTTP port wherever you want, but if you change `--ws-port` away from
> 8080 you'll lose live updates. The emulator README explains why.

---

## 5. Run the tests

### 5a. Unit tests (fast, no simulator)

```bash
dotnet test tests/SoundTouchMaui.Tests/SoundTouchMaui.Tests.csproj
```

These cover the XML serialization layer and browse-model logic.

### 5b. UI tests (Mac Catalyst + Appium)

The UI test project lives at `tests/SoundTouchMaui.UITests`. It drives the
real Mac Catalyst app through Appium's `mac2` driver, against the speaker
emulator. xUnit fixtures bring up everything for you — emulator, Appium
server, app — but they need the binaries and tooling on disk first.

One-time setup:

```bash
# Node + Appium
node --version                 # 20+
npm install -g appium
appium driver install mac2

# Grant Appium accessibility permission
#   System Settings → Privacy & Security → Accessibility →
#   add /usr/local/bin/node (or wherever your node binary lives)
```

Pre-build the artifacts that the fixtures expect to find on disk:

```bash
# 1) Emulator (so the fixture doesn't need to compile it on first run)
dotnet build src/SoundTouchMaui.Emulator/SoundTouchMaui.Emulator.csproj

# 2) Mac Catalyst app bundle (this is the binary Appium launches)
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj \
    -f net10.0-maccatalyst /p:_RequireCodeSigning=false
```

Run the tests:

```bash
dotnet test tests/SoundTouchMaui.UITests/SoundTouchMaui.UITests.csproj
```

What happens:

1. `EmulatorFixture` starts the emulator on HTTP `18090` + WebSocket `8080`.
   If something is already listening on `18090`, the fixture adopts it
   rather than starting its own — handy in CI.
2. `AppFixture` makes sure Appium is reachable on `127.0.0.1:4723`
   (starting it if it isn't) and points it at the `.app` bundle it
   discovers under `src/SoundTouch.Maui/bin/Debug/net10.0-maccatalyst/`.
3. Each test class returns the emulator to a known starting state
   (STANDBY + volume 1) so tests are order-independent.
4. On failure, `UiTestHelpers.CaptureFailureArtifactsAsync` can write a
   screenshot and page source to
   `tests/SoundTouchMaui.UITests/bin/Debug/net10.0/artifacts/`.

If you'd rather run Appium yourself (for the live log output):

```bash
appium --log appium.log
```

The fixture detects the existing server and won't try to spawn another.

#### Common UI-test gotchas

- **First run hangs at "starting app"** — accessibility permission for the
  `node` binary is the usual culprit. Open System Settings → Privacy &
  Security → Accessibility and confirm `node` is in the list and toggled on.
- **"App bundle not found"** — Mac Catalyst output is named after
  `ApplicationTitle` (`AfterTouch.app`), and the test fixture discovers
  it by globbing `*.app`. If you have stale bundles from an old project
  name in that directory, delete `src/SoundTouch.Maui/bin` and rebuild.
- **Tests can't connect to the emulator** — make sure port `18090` is free
  (`lsof -i :18090`) and that the emulator wasn't left running from a
  previous broken session.

---

## 6. AI-assisted visual workflow (DevFlow)

The repo is wired for [.NET MAUI DevFlow](https://learn.microsoft.com/en-us/dotnet/maui/developer-tools/devflow/?view=net-maui-10.0)
so a local AI agent can inspect the live visual tree, take screenshots,
and interact with the running app instead of guessing from XAML alone.

```bash
dotnet tool restore
dotnet build src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst /p:_RequireCodeSigning=false
open src/SoundTouch.Maui/bin/Debug/net10.0-maccatalyst/maccatalyst-arm64/AfterTouch.app
dotnet maui devflow list   # confirm the running agent is visible
dotnet maui devflow mcp    # start the MCP server used by AI agents
```

The DevFlow agent registers itself only in `DEBUG` builds. Mac Catalyst
and iOS Simulator are the best-supported local targets.

If you launch MAUI targets through the Aspire AppHost instead of starting the
platform build directly, the AppHost's iOS simulator and Android emulator
resources require the Microsoft DevTunnel CLI for OTLP forwarding. On Windows,
install it with:

```powershell
winget install Microsoft.devtunnel
devtunnel user login
```

For the current Windows install and PATH details, see Microsoft Learn:
https://learn.microsoft.com/en-us/azure/developer/dev-tunnels/get-started?tabs=windows

---

## 7. Project layout

```
SoundTouchMaui/
├── dotnet-tools.json            # Repo-local Microsoft.Maui.Cli tool manifest
├── src/
│   ├── SoundTouch/              # Git submodule for gesellix/Bose-SoundTouch
│   ├── SoundTouch.Maui/         # The MAUI app
│   ├── SoundTouchMaui.Emulator/        # ASP.NET Core speaker emulator (HTTP + WS)
│   ├── SoundTouchMaui.Emulator.Client/ # Generated OpenAPI client used by tests
│   ├── SoundTouchMaui.AppHost/         # Aspire AppHost for local orchestration
│   └── SoundTouchMaui.ServiceDefaults/ # Aspire shared service defaults
├── tests/
│   ├── SoundTouchMaui.Tests/    # XML / browse-model unit tests (runs on Linux too)
│   └── SoundTouchMaui.UITests/  # Appium-driven Mac Catalyst UI tests
├── docs/                        # ADRs and README screenshots
└── .github/workflows/           # CI: ci.yml (format + tests + release builds)
```

---

## 8. Style notes

- Follow the existing AutomationId convention (`SetupConnectButton`,
  `MainPlayPauseButton`, etc.). UI tests rely on these — adding new
  primary controls without an AutomationId effectively breaks the
  contract with the test suite.
- Prefer adding XAML-side `SemanticProperties.Description` for any new
  interactive control. The DevFlow agent uses it.
- Don't bypass the speaker emulator in tests. Talking directly to a
  device makes tests non-deterministic and risks accidental loud playback;
  the emulator was added specifically to avoid that.

---

## 9. Submitting changes

1. Branch off `main`.
2. Run the unit tests (`dotnet test tests/SoundTouchMaui.Tests`).
3. If you touched anything on a page with an existing UI test, run the
   UI tests too (`dotnet test tests/SoundTouchMaui.UITests`). They take
   a couple of minutes locally.
4. Open a PR against `main`. GitHub Actions will run unit + UI tests on
   `macos-15`; the workflow lives at `.github/workflows/ci.yml`.
