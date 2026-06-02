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
var emulator = builder
    .AddProject<Projects.SoundTouchMaui_Emulator>("soundtouch-emulator")
    .WithHttpEndpoint(port: 8090, name: "http-api")
    .WithHttpEndpoint(port: 8080, name: "websocket");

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

maui.AddWindowsDevice();
maui.AddMacCatalystDevice();

// iPhone / iPad / Android targets need the `devtunnel` CLI installed and
// authenticated. Install: `brew tap microsoft/devtunnel && brew install --cask devtunnel`
// then `devtunnel user login`. Until then, these resources will land in
// FailedToStart — Mac Catalyst keeps working regardless.

maui.AddiOSSimulator("iphone-17-pro", simulatorId: "9102A0D5-1004-4ABF-8BB8-00B952453DAE")
    .WithOtlpDevTunnel();

maui.AddiOSSimulator("ipad-pro-13", simulatorId: "C5C02769-7493-495A-9723-65744DFF075B")
    .WithOtlpDevTunnel();

maui.AddAndroidEmulator().WithOtlpDevTunnel();

builder.Build().Run();
