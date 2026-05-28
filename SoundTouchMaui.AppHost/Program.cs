var builder = DistributedApplication.CreateBuilder(args);

// The MAUI app runs on-device (phone / tablet / desktop) so it cannot be
// orchestrated directly by the AppHost. Instead we expose the Aspire
// dashboard's OTLP endpoint so the MAUI app can send telemetry to it.
//
// To connect the MAUI app, set the OTEL_EXPORTER_OTLP_ENDPOINT environment
// variable (or appsettings key) to the dashboard's OTLP ingestion endpoint,
// e.g. http://<host-machine-ip>:18889 when running locally.

builder.Build().Run();
