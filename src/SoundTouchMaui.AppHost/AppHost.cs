using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = DistributedApplication.CreateBuilder(args);

// External OTLP endpoint for deployed soundtouch-service instances running on
// SoundTouch speakers — surfaced as an Aspire parameter so it's visible in the
// dashboard and overridable per developer.
var deployedDeviceOtlpEndpoint = builder.AddParameter(
    "deployed-device-otlp-endpoint",
    value: "http://host.docker.internal:21213",
    publishValueAsDefault: true
);

// The Go OTel SDK in pkg/telemetry uses HTTP exporters, so each Go resource
// gets the dashboard's HTTP OTLP endpoint plus the http/protobuf protocol.
// Aspire's default OTEL_EXPORTER_OTLP_ENDPOINT points at the gRPC port,
// which our HTTP exporters can't talk to.
const string goOtlpEndpoint = "http://localhost:21213";

// SoundTouch speaker emulator — provides a fake speaker on localhost so the
// MAUI app can be developed and tested without a real Bose SoundTouch device.
// The emulator self-binds 8090/8080 via ConfigureKestrel (so CLI runs and UI
// tests work without Aspire), so we register the endpoints with
// `isProxied: false` — otherwise DCP also binds 127.0.0.1:8090/8080 and
// reverse-proxies to a random ASPNETCORE_URLS port the emulator never
// listens on, which makes clients hang on connect.
var emulator = builder
    .AddProject<Projects.SoundTouchMaui_Emulator>("soundtouch-emulator")
    .WithHttpEndpoint(port: 8090, name: "http-api", isProxied: false)
    .WithHttpEndpoint(port: 8080, name: "websocket", isProxied: false);

var soundtouchService = builder
    .AddGolangApp(
        name: "soundtouch-service",
        workingDirectory: "../SoundTouch",
        executable: "./cmd/soundtouch-service"
    )
    .WithHttpEndpoint(env: "PORT")
    .WithEnvironment("OTEL_SERVICE_NAME", "soundtouch-service")
    .WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT", goOtlpEndpoint)
    .WithEnvironment("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf");

var soundtouchWeb = builder
    .AddGolangApp(
        name: "soundtouch-web",
        workingDirectory: "../SoundTouch",
        executable: "./cmd/soundtouch-web"
    )
    .WithHttpEndpoint(env: "PORT")
    .WithEnvironment("OTEL_SERVICE_NAME", "soundtouch-web")
    .WithEnvironment("OTEL_EXPORTER_OTLP_ENDPOINT", goOtlpEndpoint)
    .WithEnvironment("OTEL_EXPORTER_OTLP_PROTOCOL", "http/protobuf")
    .WithReference(soundtouchService)
    .WaitFor(soundtouchService);

var maui = builder.AddMauiProject("soundtouch-maui", "../SoundTouch.Maui/SoundTouchMaui.csproj");

maui.AddMacCatalystDevice();

// iPhone / iPad / Android targets need the `devtunnel` CLI installed and
// authenticated. Install: `brew tap microsoft/devtunnel && brew install --cask devtunnel`
// then `devtunnel user login`. Until then, these resources will land in
// FailedToStart — Mac Catalyst keeps working regardless.

// .NET 10's iOS SDK ignores the legacy `_DeviceName` MSBuild property that
// Aspire.Hosting.Maui emits and instead requires `--device <UDID>` on the
// dotnet run command line (see ComputeAvailableDevices target). Without it,
// the SDK aborts with "Unable to run this project because multiple devices
// are available." We append the flag ourselves until Aspire.Hosting.Maui
// catches up.
const string iPhone17ProUdid = "9102A0D5-1004-4ABF-8BB8-00B952453DAE";
const string iPadPro13Udid = "C5C02769-7493-495A-9723-65744DFF075B";

maui.AddiOSSimulator("iphone-17-pro", simulatorId: iPhone17ProUdid)
    .WithArgs("--device", iPhone17ProUdid)
    .WithOtlpDevTunnel();

maui.AddiOSSimulator("ipad-pro-13", simulatorId: iPadPro13Udid)
    .WithArgs("--device", iPadPro13Udid)
    .WithOtlpDevTunnel();

// AddAndroidEmulator() only emits `-p:AdbTarget=-e`, expecting an AVD to
// already be booted; otherwise the SDK aborts with "No devices are available
// for this project." We boot one ourselves as a sibling executable resource
// and gate the MAUI deploy on a health check that waits for
// `sys.boot_completed=1` over adb.
const string androidAvdName = "Pixel_API_36";
var androidSdkRoot =
    Environment.GetEnvironmentVariable("ANDROID_HOME")
    ?? Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT")
    ?? throw new InvalidOperationException(
        "ANDROID_HOME / ANDROID_SDK_ROOT is not set; cannot locate the Android emulator binary."
    );
var emulatorBinary = Path.Combine(androidSdkRoot, "emulator", "emulator");
var adbBinary = Path.Combine(androidSdkRoot, "platform-tools", "adb");

builder
    .Services.AddHealthChecks()
    .AddAsyncCheck(
        "android-emulator-booted",
        async ct =>
        {
            try
            {
                using var process = Process.Start(
                    new ProcessStartInfo(adbBinary, "shell getprop sys.boot_completed")
                    {
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                    }
                )!;
                var stdout = (await process.StandardOutput.ReadToEndAsync(ct)).Trim();
                await process.WaitForExitAsync(ct);
                return process.ExitCode == 0 && stdout == "1"
                    ? HealthCheckResult.Healthy()
                    : HealthCheckResult.Unhealthy(
                        $"adb getprop sys.boot_completed returned '{stdout}' (exit {process.ExitCode})"
                    );
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Unhealthy(ex.Message);
            }
        }
    );

var androidAvd = builder
    .AddExecutable(
        "android-avd",
        emulatorBinary,
        ".",
        "-avd",
        androidAvdName,
        "-no-snapshot-save",
        "-no-boot-anim"
    )
    .WithHealthCheck("android-emulator-booted");

maui.AddAndroidEmulator().WaitFor(androidAvd).WithOtlpDevTunnel();

builder.Build().Run();
