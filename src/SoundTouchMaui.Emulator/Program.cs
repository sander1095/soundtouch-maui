using System.Xml.Linq;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using SoundTouchMaui.Emulator;
using SoundTouchMaui.Emulator.Models;

var builder = WebApplication.CreateBuilder(args);

// Pulls in OpenTelemetry logging/metrics/tracing + OTLP exporter when
// OTEL_EXPORTER_OTLP_ENDPOINT is set (Aspire injects it). Without it the
// exporter is skipped, so standalone CLI runs still work unchanged.
builder.AddServiceDefaults();

// ServiceDefaults targets MAUI clients and skips server-side instrumentation,
// so add ASP.NET Core hooks here for incoming-request traces and metrics.
builder
    .Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation())
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation());

var httpPort = ResolvePort(args, "--http-port", "EMULATOR_HTTP_PORT", 8090);
var wsPort = ResolvePort(args, "--ws-port", "EMULATOR_WS_PORT", 8080);
var sharedPort = httpPort == wsPort;

builder.Services.AddSingleton<SpeakerState>();
builder.Services.AddSingleton<WebSocketManager>();
builder.Services.AddOpenApi();

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(httpPort);
    if (!sharedPort)
    {
        options.ListenAnyIP(wsPort);
    }
});

var app = builder.Build();
app.UseWebSockets();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.Use(
    async (context, next) =>
    {
        var isWsPort = context.Connection.LocalPort == wsPort;

        if (isWsPort && context.Request.Path == "/")
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                if (!sharedPort)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await next();
                return;
            }

            var requestedGabbo = context.WebSockets.WebSocketRequestedProtocols.Any(protocol =>
                string.Equals(
                    protocol,
                    WebSocketManager.SubProtocol,
                    StringComparison.OrdinalIgnoreCase
                )
            );

            if (!requestedGabbo)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync("Missing gabbo subprotocol");
                return;
            }

            var manager = context.RequestServices.GetRequiredService<WebSocketManager>();
            var socket = await context.WebSockets.AcceptWebSocketAsync(
                WebSocketManager.SubProtocol
            );
            await manager.HandleConnectionAsync(socket, context.RequestAborted);
            return;
        }

        if (!sharedPort && isWsPort)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next();
    }
);

app.MapGet(
        "/",
        () => Results.Text("SoundTouch emulator — see /openapi/v1.json for API spec", "text/plain")
    )
    .ExcludeFromDescription();

// GET endpoints — return typed models, serialized to XML
app.MapGet("/info", (SpeakerState state) => Xml(state.GetInfo()))
    .WithName("GetInfo")
    .WithDescription("Returns speaker identity, components, and network info.")
    .Produces<InfoResponse>(200, "application/xml");
app.MapGet("/now_playing", (SpeakerState state) => Xml(state.GetNowPlaying()))
    .WithName("GetNowPlaying")
    .WithDescription(
        "Returns current playback state including source, track, art, and play status."
    )
    .Produces<NowPlayingResponse>(200, "application/xml");
app.MapGet("/volume", (SpeakerState state) => Xml(state.GetVolume()))
    .WithName("GetVolume")
    .WithDescription("Returns current volume level and mute state.")
    .Produces<VolumeResponse>(200, "application/xml");
app.MapGet("/bass", (SpeakerState state) => Xml(state.GetBass()))
    .WithName("GetBass")
    .WithDescription("Returns current bass level.")
    .Produces<BassResponse>(200, "application/xml");
app.MapGet("/bassCapabilities", (SpeakerState state) => Xml(state.GetBassCapabilities()))
    .WithName("GetBassCapabilities")
    .WithDescription("Returns bass range (min/max/default) and availability.")
    .Produces<BassCapabilitiesResponse>(200, "application/xml");
app.MapGet("/presets", (SpeakerState state) => Xml(state.GetPresets()))
    .WithName("GetPresets")
    .WithDescription("Returns populated preset slots only (empty slots are omitted).")
    .Produces<PresetsResponse>(200, "application/xml");
app.MapGet("/sources", (SpeakerState state) => Xml(state.GetSources()))
    .WithName("GetSources")
    .WithDescription("Returns available input sources (AUX, Bluetooth, TuneIn, etc.).")
    .Produces<SourcesResponse>(200, "application/xml");
app.MapGet("/recents", (SpeakerState state) => Xml(state.GetRecents()))
    .WithName("GetRecents")
    .WithDescription("Returns recently played items.")
    .Produces<RecentsResponse>(200, "application/xml");

// POST endpoints — accept XML bodies, parse with XElement
app.MapPost(
        "/key",
        async (
            HttpContext context,
            SpeakerState state,
            WebSocketManager webSockets,
            CancellationToken ct
        ) =>
        {
            var payload = await ReadXmlAsync(context.Request, ct);
            if (payload is null || payload.Name.LocalName != "key")
            {
                return Results.BadRequest("Expected <key> XML payload.");
            }

            var keyState = (string?)payload.Attribute("state") ?? string.Empty;
            var keyName = payload.Value.Trim();
            var update = state.ApplyKey(keyState, keyName);
            await webSockets.BroadcastAsync(update, ct);
            return Results.Ok();
        }
    )
    .WithName("PostKey")
    .WithDescription("Send a key press/release (PLAY, PAUSE, VOLUME_UP, PRESET_1, etc.).")
    .Accepts<KeyRequest>("application/xml")
    .Produces(200);

app.MapPost(
        "/volume",
        async (
            HttpContext context,
            SpeakerState state,
            WebSocketManager webSockets,
            CancellationToken ct
        ) =>
        {
            var payload = await ReadXmlAsync(context.Request, ct);
            if (
                payload is null
                || payload.Name.LocalName != "volume"
                || !int.TryParse(payload.Value.Trim(), out var volume)
            )
            {
                return Results.BadRequest("Expected <volume>int</volume> XML payload.");
            }

            var update = state.SetVolume(volume);
            await webSockets.BroadcastAsync(update, ct);
            return Results.Ok();
        }
    )
    .WithName("PostVolume")
    .WithDescription("Set volume level (0-100).")
    .Accepts<VolumeSetRequest>("application/xml")
    .Produces(200);

app.MapPost(
        "/bass",
        async (
            HttpContext context,
            SpeakerState state,
            WebSocketManager webSockets,
            CancellationToken ct
        ) =>
        {
            var payload = await ReadXmlAsync(context.Request, ct);
            if (
                payload is null
                || payload.Name.LocalName != "bass"
                || !int.TryParse(payload.Value.Trim(), out var bass)
            )
            {
                return Results.BadRequest("Expected <bass>int</bass> XML payload.");
            }

            var update = state.SetBass(bass);
            await webSockets.BroadcastAsync(update, ct);
            return Results.Ok();
        }
    )
    .WithName("PostBass")
    .WithDescription("Set bass level (-9 to 0).")
    .Accepts<BassSetRequest>("application/xml")
    .Produces(200);

app.MapPost(
        "/select",
        async (
            HttpContext context,
            SpeakerState state,
            WebSocketManager webSockets,
            CancellationToken ct
        ) =>
        {
            var payload = await ReadXmlAsync(context.Request, ct);
            if (
                payload is null
                || !string.Equals(
                    payload.Name.LocalName,
                    "ContentItem",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                return Results.BadRequest("Expected <ContentItem> XML payload.");
            }

            var contentItem = ContentItemModelFromElement(payload);
            var update = state.SelectContentItem(contentItem);
            await webSockets.BroadcastAsync(update, ct);
            return Results.Ok();
        }
    )
    .WithName("PostSelect")
    .WithDescription("Select a content item to play (source, location, etc.).")
    .Accepts<ContentItemModel>("application/xml")
    .Produces(200);

app.MapPost(
        "/storePreset",
        async (
            HttpContext context,
            SpeakerState state,
            WebSocketManager webSockets,
            CancellationToken ct
        ) =>
        {
            var payload = await ReadXmlAsync(context.Request, ct);
            if (payload is null || payload.Name.LocalName != "preset")
            {
                return Results.BadRequest("Expected <preset> XML payload.");
            }

            var idValue = (string?)payload.Attribute("id");
            if (!int.TryParse(idValue, out var presetId) || presetId < 1 || presetId > 6)
            {
                return Results.BadRequest("Preset id must be 1..6.");
            }

            var contentElement = payload
                .Elements()
                .FirstOrDefault(element =>
                    string.Equals(
                        element.Name.LocalName,
                        "ContentItem",
                        StringComparison.OrdinalIgnoreCase
                    )
                    || string.Equals(
                        element.Name.LocalName,
                        "contentItem",
                        StringComparison.OrdinalIgnoreCase
                    )
                );

            if (contentElement is null)
            {
                return Results.BadRequest("Preset payload requires a ContentItem element.");
            }

            var update = state.StorePreset(presetId, ContentItemModelFromElement(contentElement));
            await webSockets.BroadcastAsync(update, ct);
            return Results.Ok();
        }
    )
    .WithName("PostStorePreset")
    .WithDescription("Store a ContentItem into a preset slot (1-6).")
    .Accepts<PresetStoreRequest>("application/xml")
    .Produces(200);

app.Logger.LogInformation(
    "Starting SoundTouch emulator on HTTP port {HttpPort} and WebSocket port {WsPort}",
    httpPort,
    wsPort
);

app.Run();
return;

// Serialize a model object to XML and return as application/xml content
static IResult Xml<T>(T model)
    where T : class => Results.Text(XmlHelper.Serialize(model), "application/xml");

static async Task<XElement?> ReadXmlAsync(HttpRequest request, CancellationToken ct)
{
    using var reader = new StreamReader(request.Body);
    var body = await reader.ReadToEndAsync(ct);
    return string.IsNullOrWhiteSpace(body) ? null : XDocument.Parse(body).Root;
}

static ContentItemModel ContentItemModelFromElement(XElement element)
{
    bool.TryParse((string?)element.Attribute("isPresetable"), out var isPresetable);

    return new ContentItemModel
    {
        Source = (string?)element.Attribute("source") ?? string.Empty,
        Type = (string?)element.Attribute("type") ?? string.Empty,
        Location = (string?)element.Attribute("location") ?? string.Empty,
        SourceAccount = (string?)element.Attribute("sourceAccount") ?? string.Empty,
        IsPresetable = isPresetable,
        ItemName = (string?)element.Element("itemName") ?? string.Empty,
        ContainerArt = (string?)element.Element("containerArt"),
    };
}

static int ResolvePort(string[] args, string argumentName, string environmentName, int defaultPort)
{
    for (var index = 0; index < args.Length; index++)
    {
        var argument = args[index];
        if (
            string.Equals(argument, argumentName, StringComparison.OrdinalIgnoreCase)
            && index + 1 < args.Length
            && int.TryParse(args[index + 1], out var parsedPort)
        )
        {
            return parsedPort;
        }

        var prefix = argumentName + "=";
        if (
            argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(argument[prefix.Length..], out parsedPort)
        )
        {
            return parsedPort;
        }
    }

    var environmentValue = Environment.GetEnvironmentVariable(environmentName);
    return int.TryParse(environmentValue, out var port) ? port : defaultPort;
}
