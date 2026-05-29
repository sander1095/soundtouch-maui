using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);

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

app.Use(async (context, next) =>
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

        var requestedGabbo = context.WebSockets.WebSocketRequestedProtocols
            .Any(protocol => string.Equals(protocol, WebSocketManager.SubProtocol, StringComparison.OrdinalIgnoreCase));

        if (!requestedGabbo)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Missing gabbo subprotocol");
            return;
        }

        var manager = context.RequestServices.GetRequiredService<WebSocketManager>();
        var socket = await context.WebSockets.AcceptWebSocketAsync(WebSocketManager.SubProtocol);
        await manager.HandleConnectionAsync(socket, context.RequestAborted);
        return;
    }

    if (!sharedPort && isWsPort)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    await next();
});

app.MapGet("/", () => Results.Text("SoundTouch emulator — see /openapi/v1.json for API spec", "text/plain"))
    .ExcludeFromDescription();
app.MapGet("/info", (SpeakerState state) => Xml(state.GetInfoXml()))
    .WithName("GetInfo").WithDescription("Returns speaker identity, components, and network info.");
app.MapGet("/now_playing", (SpeakerState state) => Xml(state.GetNowPlayingXml()))
    .WithName("GetNowPlaying").WithDescription("Returns current playback state including source, track, art, and play status.");
app.MapGet("/volume", (SpeakerState state) => Xml(state.GetVolumeXml()))
    .WithName("GetVolume").WithDescription("Returns current volume level and mute state.");
app.MapGet("/bass", (SpeakerState state) => Xml(state.GetBassXml()))
    .WithName("GetBass").WithDescription("Returns current bass level.");
app.MapGet("/bassCapabilities", (SpeakerState state) => Xml(state.GetBassCapabilitiesXml()))
    .WithName("GetBassCapabilities").WithDescription("Returns bass range (min/max/default) and availability.");
app.MapGet("/presets", (SpeakerState state) => Xml(state.GetPresetsXml()))
    .WithName("GetPresets").WithDescription("Returns the 6 preset slots (populated and empty).");
app.MapGet("/sources", (SpeakerState state) => Xml(state.GetSourcesXml()))
    .WithName("GetSources").WithDescription("Returns available input sources (AUX, Bluetooth, TuneIn, etc.).");
app.MapGet("/recents", (SpeakerState state) => Xml(state.GetRecentsXml()))
    .WithName("GetRecents").WithDescription("Returns recently played items.");

app.MapPost("/key", async (HttpContext context, SpeakerState state, WebSocketManager webSockets, CancellationToken ct) =>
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
}).WithName("PostKey").WithDescription("Send a key press/release (PLAY, PAUSE, VOLUME_UP, PRESET_1, etc.).");

app.MapPost("/volume", async (HttpContext context, SpeakerState state, WebSocketManager webSockets, CancellationToken ct) =>
{
    var payload = await ReadXmlAsync(context.Request, ct);
    if (payload is null || payload.Name.LocalName != "volume" || !int.TryParse(payload.Value.Trim(), out var volume))
    {
        return Results.BadRequest("Expected <volume>int</volume> XML payload.");
    }

    var update = state.SetVolume(volume);
    await webSockets.BroadcastAsync(update, ct);
    return Results.Ok();
}).WithName("PostVolume").WithDescription("Set volume level (0-100).");

app.MapPost("/bass", async (HttpContext context, SpeakerState state, WebSocketManager webSockets, CancellationToken ct) =>
{
    var payload = await ReadXmlAsync(context.Request, ct);
    if (payload is null || payload.Name.LocalName != "bass" || !int.TryParse(payload.Value.Trim(), out var bass))
    {
        return Results.BadRequest("Expected <bass>int</bass> XML payload.");
    }

    var update = state.SetBass(bass);
    await webSockets.BroadcastAsync(update, ct);
    return Results.Ok();
}).WithName("PostBass").WithDescription("Set bass level (-9 to 0).");

app.MapPost("/select", async (HttpContext context, SpeakerState state, WebSocketManager webSockets, CancellationToken ct) =>
{
    var payload = await ReadXmlAsync(context.Request, ct);
    if (payload is null || !string.Equals(payload.Name.LocalName, "ContentItem", StringComparison.OrdinalIgnoreCase))
    {
        return Results.BadRequest("Expected <ContentItem> XML payload.");
    }

    var contentItem = SpeakerContentItem.FromElement(payload);
    var update = state.SelectContentItem(contentItem);
    await webSockets.BroadcastAsync(update, ct);
    return Results.Ok();
}).WithName("PostSelect").WithDescription("Select a content item to play (source, location, etc.).");

app.MapPost("/storePreset", async (HttpContext context, SpeakerState state, WebSocketManager webSockets, CancellationToken ct) =>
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

    var contentElement = payload.Elements().FirstOrDefault(element =>
        string.Equals(element.Name.LocalName, "ContentItem", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(element.Name.LocalName, "contentItem", StringComparison.OrdinalIgnoreCase));

    if (contentElement is null)
    {
        return Results.BadRequest("Preset payload requires a ContentItem element.");
    }

    var update = state.StorePreset(presetId, SpeakerContentItem.FromElement(contentElement));
    await webSockets.BroadcastAsync(update, ct);
    return Results.Ok();
}).WithName("PostStorePreset").WithDescription("Store a ContentItem into a preset slot (1-6).");

app.Logger.LogInformation(
    "Starting SoundTouch emulator on HTTP port {HttpPort} and WebSocket port {WsPort}",
    httpPort,
    wsPort);

app.Run();
return;

static IResult Xml(string xml) => Results.Text(xml, "application/xml");

static async Task<XElement?> ReadXmlAsync(HttpRequest request, CancellationToken ct)
{
    using var reader = new StreamReader(request.Body);
    var body = await reader.ReadToEndAsync(ct);
    return string.IsNullOrWhiteSpace(body) ? null : XDocument.Parse(body).Root;
}

static int ResolvePort(string[] args, string argumentName, string environmentName, int defaultPort)
{
    for (var index = 0; index < args.Length; index++)
    {
        var argument = args[index];
        if (string.Equals(argument, argumentName, StringComparison.OrdinalIgnoreCase) &&
            index + 1 < args.Length &&
            int.TryParse(args[index + 1], out var parsedPort))
        {
            return parsedPort;
        }

        var prefix = argumentName + "=";
        if (argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(argument[prefix.Length..], out parsedPort))
        {
            return parsedPort;
        }
    }

    var environmentValue = Environment.GetEnvironmentVariable(environmentName);
    return int.TryParse(environmentValue, out var port) ? port : defaultPort;
}

