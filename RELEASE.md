# Building & deploying to real devices

This document covers Release configuration builds and side-loading onto
real hardware. For day-to-day development against simulators and
emulators, see the **Build & run** section of [`README.md`](README.md).

## Prerequisites

| Need | Where |
| --- | --- |
| .NET 10 SDK | `dotnet --version` should report `10.0.300+` |
| MAUI workload | `dotnet workload install maui` |
| Xcode (iOS / MacCatalyst) | Mac App Store; opened once to accept the licence |
| Android SDK + Java 17+ JDK | `ANDROID_HOME` set; `adb`, `apksigner`, `zipalign` on PATH |
| Apple Developer account | Required for iOS device deployment; optional for MacCatalyst dev signing |

Verify the toolchain with:

```bash
dotnet --info
dotnet workload list
```

## A note about the application identifier

The bundle/app id is `com.stenbrinke.aftertouchmobile`. If you fork this
repo and want your own identifier, edit `src/SoundTouch.Maui/SoundTouchMaui.csproj`:

```xml
<ApplicationId>com.yourdomain.aftertouch</ApplicationId>
```

You'll also need to bump versions on every release:

```xml
<ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>  <!-- user-facing -->
<ApplicationVersion>1</ApplicationVersion>                  <!-- monotonically increasing -->
```

---

## Android

### Build a release APK / AAB

```bash
# Standalone APK (sideload-friendly)
dotnet publish src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-android -c Release \
  -p:AndroidPackageFormat=apk \
  -p:AndroidKeyStore=true \
  -p:AndroidSigningKeyStore=$HOME/.android/release.keystore \
  -p:AndroidSigningKeyAlias=aftertouch \
  -p:AndroidSigningKeyPass=env:KEYSTORE_PASS \
  -p:AndroidSigningStorePass=env:KEYSTORE_PASS

# Google Play AAB
dotnet publish src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-android -c Release \
  -p:AndroidPackageFormat=aab \
  -p:AndroidKeyStore=true \
  -p:AndroidSigningKeyStore=$HOME/.android/release.keystore \
  -p:AndroidSigningKeyAlias=aftertouch \
  -p:AndroidSigningKeyPass=env:KEYSTORE_PASS \
  -p:AndroidSigningStorePass=env:KEYSTORE_PASS
```

Generate a keystore once and reuse it (the alias must match the build args):

```bash
keytool -genkeypair -v \
  -keystore $HOME/.android/release.keystore \
  -alias aftertouch \
  -keyalg RSA -keysize 2048 -validity 10000
```

Output lands under `src/SoundTouch.Maui/bin/Release/net10.0-android/publish/` —
look for `*-Signed.apk` (or `.aab` for Play Store upload).

### Install on a real Android device

```bash
# Enable Developer Options → USB debugging on the phone, then:
adb devices                                    # confirm device shows up
adb install -r path/to/com.yourdomain.aftertouch-Signed.apk
adb shell am start -n com.yourdomain.aftertouch/crc64f469935e2d061b06.MainActivity
```

If sideloading a debug APK fails with
`No assemblies found in '.../files/.__override__/...'`, rebuild with
`-p:EmbedAssembliesIntoApk=true` — Fast Deploy requires `dotnet build -t:Run`
to push the assemblies to the device separately.

### Cleartext HTTP

The manifest already opts in via `android:usesCleartextTraffic="true"` and
`network_security_config.xml`. No further changes needed for HTTP-only
speakers.

---

## iOS (iPhone / iPad)

### Real device build

You need a paid Apple Developer account, an App ID, and a provisioning
profile. Easiest path:

1. Open the project in Visual Studio for Mac, JetBrains Rider, or
   `dotnet build` from the command line with the right signing options.
2. Plug the device in and trust the host.
3. Identify your signing identity:

   ```bash
   security find-identity -v -p codesigning | grep "Apple Development"
   ```

4. Build:

   ```bash
   dotnet publish src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-ios -c Release \
     -p:RuntimeIdentifier=ios-arm64 \
     -p:CodesignKey="Apple Development: Your Name (TEAMID)" \
     -p:CodesignProvision="Your Provisioning Profile Name"
   ```

The signed `.ipa` lands under `src/SoundTouch.Maui/bin/Release/net10.0-ios/ios-arm64/publish/`.

### Install on the device

```bash
# Requires ideviceinstaller (brew install libimobiledevice ideviceinstaller)
ideviceinstaller -i src/SoundTouch.Maui/bin/Release/net10.0-ios/ios-arm64/publish/SoundTouchMaui.ipa
```

Or use Xcode's **Window → Devices and Simulators** to drag the `.ipa`
onto the connected device.

### App Store

For TestFlight / App Store, use:

```bash
dotnet publish -f net10.0-ios -c Release -p:ArchiveOnBuild=true ...
```

…then submit via `xcrun altool` or `Transporter`. App Store distribution
also requires `ITSAppUsesNonExemptEncryption` in `Info.plist` (set it to
`false` unless your build adds crypto).

### Local network prompt

iOS 14+ shows a one-time "Allow on local network?" prompt the first time
the app issues a request to a RFC1918 address. The
`NSLocalNetworkUsageDescription` string in `src/SoundTouch.Maui/Platforms/iOS/Info.plist`
is what the user reads.

---

## MacCatalyst

### Personal use (developer-signed)

```bash
dotnet publish src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst -c Release \
  -p:CreatePackage=false \
  -p:RuntimeIdentifiers=maccatalyst-x64\;maccatalyst-arm64 \
  -p:CodesignKey="Apple Development: Your Name (TEAMID)"

open src/SoundTouch.Maui/bin/Release/net10.0-maccatalyst/maccatalyst-arm64/publish/SoundTouchMaui.app
```

Unsigned MacCatalyst builds will launch but Sequoia's local-network
privacy gate may block the speaker request — sign the app even for
personal use to get the system prompt.

### Distribute outside the Mac App Store

You'll want to **notarize** the app so macOS Gatekeeper accepts it:

```bash
# 1. Archive
dotnet publish src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-maccatalyst -c Release \
  -p:CreatePackage=true \
  -p:EnablePackageSigning=true \
  -p:CodesignKey="Developer ID Application: Your Name (TEAMID)" \
  -p:CodesignProvision="..."

# 2. Notarize the .pkg (or .app archive)
xcrun notarytool submit src/SoundTouch.Maui/bin/Release/.../SoundTouchMaui.pkg \
  --apple-id you@example.com --team-id TEAMID --password @keychain:NOTARYTOOL --wait

# 3. Staple
xcrun stapler staple src/SoundTouch.Maui/bin/Release/.../SoundTouchMaui.pkg
```

### Mac App Store

For MAS distribution, `Entitlements.plist` is already set up with
`com.apple.security.app-sandbox` and `com.apple.security.network.client`.
You'll need a separate "Mac App Store" provisioning profile and to bump
both `ApplicationDisplayVersion` and `ApplicationVersion` for every
upload.

---

## Windows

Windows builds require a Windows host (`net10.0-windows10.0.19041.0` is
not buildable from macOS / Linux).

### Unpackaged (self-contained `.exe`)

```powershell
dotnet publish src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-windows10.0.19041.0 -c Release `
  -p:RuntimeIdentifier=win10-x64 `
  -p:PublishSingleFile=true `
  -p:SelfContained=true `
  -p:WindowsPackageType=None
```

Yields a `SoundTouchMaui.exe` plus runtime dependencies under
`src\SoundTouch.Maui\bin\Release\net10.0-windows10.0.19041.0\win10-x64\publish\`.
Copy the folder to the target machine — no install step required.

### MSIX (Microsoft Store)

```powershell
dotnet publish src/SoundTouch.Maui/SoundTouchMaui.csproj -f net10.0-windows10.0.19041.0 -c Release `
  -p:GenerateAppxPackageOnBuild=true `
  -p:WindowsPackageType=MSIX `
  -p:AppxBundlePlatforms="x64|arm64"
```

You'll need to either side-load the MSIX (requires the developer
certificate to be trusted on the target machine) or submit it through
Partner Center.

---

## Release checklist

- [ ] Bump `ApplicationDisplayVersion` and `ApplicationVersion` in `src/SoundTouch.Maui/SoundTouchMaui.csproj`.
- [ ] Update [`README.md`](README.md) screenshots if the UI changed.
- [ ] Confirm `dotnet build` for every target framework succeeds.
- [ ] Smoke-test against a real speaker on each platform you ship.
- [ ] Tag the release: `git tag v1.x.y && git push --tags`.
- [ ] Attach signed binaries (APK, IPA, PKG, MSIX, ZIP) to the GitHub release.
