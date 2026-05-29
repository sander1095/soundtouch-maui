using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

var httpPort = ResolvePort(args, "--http-port", "EMULATOR_HTTP_PORT", 8090);
var wsPort = ResolvePort(args, "--ws-port", "EMULATOR_WS_PORT", 8080);
var sharedPort = httpPort == wsPort;

builder.Services.AddSingleton<SpeakerState>();
builder.Services.AddSingleton<WebSocketManager>();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info = new()
        {
            Title = "SoundTouch Emulator API",
            Version = "1.0.0",
            Description = "Emulates the Bose SoundTouch speaker HTTP control API. All request/response bodies use application/xml."
        };

        // Define reusable XML schemas as components
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas = BuildXmlSchemas();

        return Task.CompletedTask;
    });

    options.AddOperationTransformer((operation, context, _) =>
    {
        var httpMethod = context.Description.HttpMethod ?? "GET";
        var path = context.Description.RelativePath ?? "";
        var key = $"{httpMethod} /{path}";
        var operationSchemas = GetOperationSchemaMap();

        if (!operationSchemas.TryGetValue(key, out var mapping))
            return Task.CompletedTask;

        if (mapping.ResponseSchemaRef is not null)
        {
            operation.Responses ??= new OpenApiResponses();
            operation.Responses["200"] = new OpenApiResponse
            {
                Description = "OK",
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["application/xml"] = new()
                    {
                        Schema = new OpenApiSchemaReference(mapping.ResponseSchemaRef, context.Document),
                        Example = mapping.ResponseExample is not null ? JsonValue.Create(mapping.ResponseExample) : null
                    }
                }
            };
        }

        if (mapping.RequestSchemaRef is not null)
        {
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["application/xml"] = new()
                    {
                        Schema = new OpenApiSchemaReference(mapping.RequestSchemaRef, context.Document),
                        Example = mapping.RequestExample is not null ? JsonValue.Create(mapping.RequestExample) : null
                    }
                }
            };
        }

        return Task.CompletedTask;
    });
});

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
    .WithName("GetInfo").WithDescription("Returns speaker identity, components, and network info.")
    .Produces(200, contentType: "application/xml");
app.MapGet("/now_playing", (SpeakerState state) => Xml(state.GetNowPlayingXml()))
    .WithName("GetNowPlaying").WithDescription("Returns current playback state including source, track, art, and play status.")
    .Produces(200, contentType: "application/xml");
app.MapGet("/volume", (SpeakerState state) => Xml(state.GetVolumeXml()))
    .WithName("GetVolume").WithDescription("Returns current volume level and mute state.")
    .Produces(200, contentType: "application/xml");
app.MapGet("/bass", (SpeakerState state) => Xml(state.GetBassXml()))
    .WithName("GetBass").WithDescription("Returns current bass level.")
    .Produces(200, contentType: "application/xml");
app.MapGet("/bassCapabilities", (SpeakerState state) => Xml(state.GetBassCapabilitiesXml()))
    .WithName("GetBassCapabilities").WithDescription("Returns bass range (min/max/default) and availability.")
    .Produces(200, contentType: "application/xml");
app.MapGet("/presets", (SpeakerState state) => Xml(state.GetPresetsXml()))
    .WithName("GetPresets").WithDescription("Returns the 6 preset slots (populated and empty).")
    .Produces(200, contentType: "application/xml");
app.MapGet("/sources", (SpeakerState state) => Xml(state.GetSourcesXml()))
    .WithName("GetSources").WithDescription("Returns available input sources (AUX, Bluetooth, TuneIn, etc.).")
    .Produces(200, contentType: "application/xml");
app.MapGet("/recents", (SpeakerState state) => Xml(state.GetRecentsXml()))
    .WithName("GetRecents").WithDescription("Returns recently played items.")
    .Produces(200, contentType: "application/xml");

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
}).WithName("PostKey").WithDescription("Send a key press/release (PLAY, PAUSE, VOLUME_UP, PRESET_1, etc.).")
    .Accepts<string>("application/xml").Produces(200);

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
}).WithName("PostVolume").WithDescription("Set volume level (0-100).")
    .Accepts<string>("application/xml").Produces(200);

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
}).WithName("PostBass").WithDescription("Set bass level (-9 to 0).")
    .Accepts<string>("application/xml").Produces(200);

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
}).WithName("PostSelect").WithDescription("Select a content item to play (source, location, etc.).")
    .Accepts<string>("application/xml").Produces(200);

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
}).WithName("PostStorePreset").WithDescription("Store a ContentItem into a preset slot (1-6).")
    .Accepts<string>("application/xml").Produces(200);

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

static Dictionary<string, OperationSchemaMapping> GetOperationSchemaMap() => new()
{
    ["GET /info"] = new("Info", null,
        """<info deviceID="EMULATOR001"><name>Emulator Speaker</name><type>SoundTouch Emulator</type><margeAccountUUID>emulator-uuid</margeAccountUUID><margeURL>http://localhost</margeURL><components><component><componentCategory>SCM</componentCategory><softwareVersion>1.0.0.0</softwareVersion><serialNumber>EMULATOR001</serialNumber></component></components><networkInfo type="WIFI"><macAddress>00:11:22:33:44:55</macAddress><ipAddress>127.0.0.1</ipAddress></networkInfo></info>"""),
    ["GET /now_playing"] = new("NowPlaying", null,
        """<nowPlaying deviceID="EMULATOR001" source="TUNEIN" sourceAccount=""><ContentItem source="TUNEIN" type="stationurl" location="/v1/playback/station/s25111" sourceAccount="" isPresetable="true"><itemName>Radio 538</itemName></ContentItem><track></track><artist></artist><album></album><stationName>Radio 538</stationName><art artImageStatus="INVALID"></art><playStatus>PLAY_STATE</playStatus><streamType></streamType></nowPlaying>"""),
    ["GET /volume"] = new("Volume", null,
        """<volume deviceID="EMULATOR001"><targetvolume>30</targetvolume><actualvolume>30</actualvolume><muteenabled>false</muteenabled></volume>"""),
    ["GET /bass"] = new("Bass", null,
        """<bass deviceID="EMULATOR001"><targetbass>0</targetbass><actualbass>0</actualbass></bass>"""),
    ["GET /bassCapabilities"] = new("BassCapabilities", null,
        """<bassCapabilities deviceID="EMULATOR001"><bassAvailable>true</bassAvailable><bassMin>-9</bassMin><bassMax>0</bassMax><bassDefault>0</bassDefault></bassCapabilities>"""),
    ["GET /presets"] = new("Presets", null,
        """<presets><preset id="1"><ContentItem source="TUNEIN" type="stationurl" location="/v1/playback/station/s25111" sourceAccount="" isPresetable="true"><itemName>Radio 538</itemName></ContentItem></preset><preset id="2"><ContentItem source="TUNEIN" type="stationurl" location="/v1/playback/station/s6839" sourceAccount="" isPresetable="true"><itemName>BBC Radio 1</itemName></ContentItem></preset></presets>"""),
    ["GET /sources"] = new("Sources", null,
        """<sources deviceID="EMULATOR001"><sourceItem source="AUX" sourceAccount="" status="READY" isLocal="true" multiroomallowed="true">AUX IN</sourceItem><sourceItem source="BLUETOOTH" sourceAccount="" status="READY" isLocal="true" multiroomallowed="true">Bluetooth</sourceItem><sourceItem source="TUNEIN" sourceAccount="" status="READY" isLocal="false" multiroomallowed="true">TuneIn</sourceItem></sources>"""),
    ["GET /recents"] = new("Recents", null,
        """<recents><recent deviceID="EMULATOR001" utcTime="1716000000" id="1"><contentItem source="TUNEIN" type="stationurl" location="/v1/playback/station/s25111" sourceAccount="" isPresetable="true"><itemName>Radio 538</itemName></contentItem></recent></recents>"""),
    ["POST /key"] = new(null, "Key",
        RequestExample: """<key state="press" sender="Gabbo">PLAY</key>"""),
    ["POST /volume"] = new(null, "VolumeSet",
        RequestExample: """<volume>30</volume>"""),
    ["POST /bass"] = new(null, "BassSet",
        RequestExample: """<bass>-3</bass>"""),
    ["POST /select"] = new(null, "ContentItem",
        RequestExample: """<ContentItem source="TUNEIN" type="stationurl" location="/v1/playback/station/s25111" sourceAccount="" isPresetable="true"><itemName>Radio 538</itemName></ContentItem>"""),
    ["POST /storePreset"] = new(null, "PresetStore",
        RequestExample: """<preset id="1"><ContentItem source="TUNEIN" type="stationurl" location="/v1/playback/station/s25111" sourceAccount=""><itemName>Radio 538</itemName></ContentItem></preset>"""),
};

static Dictionary<string, IOpenApiSchema> BuildXmlSchemas()
{
    var schemas = new Dictionary<string, IOpenApiSchema>();

    schemas["ContentItem"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "A playable content item (station, playlist, source).",
        Xml = new OpenApiXml { Name = "ContentItem" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["source"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Source type (TUNEIN, AUX, BLUETOOTH, SPOTIFY, etc.)", Xml = new OpenApiXml { Attribute = true } },
            ["type"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Content type (stationurl, album, track, etc.)", Xml = new OpenApiXml { Attribute = true } },
            ["location"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Content location path", Xml = new OpenApiXml { Attribute = true } },
            ["sourceAccount"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Account associated with the source", Xml = new OpenApiXml { Attribute = true } },
            ["isPresetable"] = new OpenApiSchema { Type = JsonSchemaType.Boolean, Description = "Whether this item can be stored as a preset", Xml = new OpenApiXml { Attribute = true } },
            ["itemName"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Display name of the content" },
            ["containerArt"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "URL to album/station art (optional)" },
        },
        Required = new HashSet<string> { "source", "type", "location", "sourceAccount", "isPresetable", "itemName" }
    };

    schemas["Info"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Speaker identity, firmware, and network information.",
        Xml = new OpenApiXml { Name = "info" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["deviceID"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Unique device identifier (MAC address)", Xml = new OpenApiXml { Attribute = true } },
            ["name"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Speaker display name" },
            ["type"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Speaker model (e.g. SoundTouch 30)" },
            ["margeAccountUUID"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Bose account UUID" },
            ["margeURL"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Bose cloud service URL" },
            ["components"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["component"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Properties = new Dictionary<string, IOpenApiSchema>
                        {
                            ["componentCategory"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Component type (SCM)" },
                            ["softwareVersion"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Firmware version" },
                            ["serialNumber"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Component serial number" },
                        }
                    }
                }
            },
            ["networkInfo"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["type"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Network type (WIFI, ETHERNET)", Xml = new OpenApiXml { Attribute = true } },
                    ["macAddress"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "MAC address" },
                    ["ipAddress"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "IP address on the network" },
                }
            },
        }
    };

    schemas["NowPlaying"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Current playback state.",
        Xml = new OpenApiXml { Name = "nowPlaying" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["deviceID"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
            ["source"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Active source (TUNEIN, AUX, BLUETOOTH, STANDBY, etc.)", Xml = new OpenApiXml { Attribute = true } },
            ["sourceAccount"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
            ["ContentItem"] = new OpenApiSchema { Type = JsonSchemaType.Object, Description = "The content item currently playing (see ContentItem schema)" },
            ["track"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Track name" },
            ["artist"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Artist name" },
            ["album"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Album name" },
            ["stationName"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Station or source display name" },
            ["art"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Art URL (text content), with artImageStatus attribute" },
            ["playStatus"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "PLAY_STATE, PAUSE_STATE, STOP_STATE, BUFFERING_STATE" },
            ["streamType"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Stream type identifier" },
        }
    };

    schemas["Volume"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Current volume state.",
        Xml = new OpenApiXml { Name = "volume" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["deviceID"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
            ["targetvolume"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Target volume level (0-100)" },
            ["actualvolume"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Actual volume level (0-100)" },
            ["muteenabled"] = new OpenApiSchema { Type = JsonSchemaType.Boolean, Description = "Whether mute is active" },
        }
    };

    schemas["Bass"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Current bass state.",
        Xml = new OpenApiXml { Name = "bass" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["deviceID"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
            ["targetbass"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Target bass level (-9 to 0)" },
            ["actualbass"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Actual bass level (-9 to 0)" },
        }
    };

    schemas["BassCapabilities"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Bass range and availability.",
        Xml = new OpenApiXml { Name = "bassCapabilities" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["deviceID"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
            ["bassAvailable"] = new OpenApiSchema { Type = JsonSchemaType.Boolean, Description = "Whether bass adjustment is supported" },
            ["bassMin"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Minimum bass level" },
            ["bassMax"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Maximum bass level" },
            ["bassDefault"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Default bass level" },
        }
    };

    schemas["Presets"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "The 6 speaker preset slots.",
        Xml = new OpenApiXml { Name = "presets" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["preset"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Xml = new OpenApiXml { Wrapped = false },
                Items = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Xml = new OpenApiXml { Name = "preset" },
                    Properties = new Dictionary<string, IOpenApiSchema>
                    {
                        ["id"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Preset slot (1-6)", Xml = new OpenApiXml { Attribute = true } },
                        ["ContentItem"] = new OpenApiSchema { Type = JsonSchemaType.Object, Description = "Content item stored in this preset (see ContentItem schema)" },
                    }
                }
            }
        }
    };

    schemas["Sources"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Available input sources.",
        Xml = new OpenApiXml { Name = "sources" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["deviceID"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
            ["sourceItem"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Xml = new OpenApiXml { Wrapped = false },
                Items = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Xml = new OpenApiXml { Name = "sourceItem" },
                    Description = "Element text content is the display name.",
                    Properties = new Dictionary<string, IOpenApiSchema>
                    {
                        ["source"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Source identifier (AUX, BLUETOOTH, TUNEIN, etc.)", Xml = new OpenApiXml { Attribute = true } },
                        ["sourceAccount"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
                        ["status"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "READY, UNAVAILABLE", Xml = new OpenApiXml { Attribute = true } },
                        ["isLocal"] = new OpenApiSchema { Type = JsonSchemaType.Boolean, Xml = new OpenApiXml { Attribute = true } },
                        ["multiroomallowed"] = new OpenApiSchema { Type = JsonSchemaType.Boolean, Xml = new OpenApiXml { Attribute = true } },
                    }
                }
            }
        }
    };

    schemas["Recents"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Recently played items.",
        Xml = new OpenApiXml { Name = "recents" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["recent"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Xml = new OpenApiXml { Wrapped = false },
                Items = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Xml = new OpenApiXml { Name = "recent" },
                    Properties = new Dictionary<string, IOpenApiSchema>
                    {
                        ["deviceID"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
                        ["utcTime"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Unix timestamp", Xml = new OpenApiXml { Attribute = true } },
                        ["id"] = new OpenApiSchema { Type = JsonSchemaType.String, Xml = new OpenApiXml { Attribute = true } },
                        ["contentItem"] = new OpenApiSchema { Type = JsonSchemaType.Object, Description = "Content item (see ContentItem schema)" },
                    }
                }
            }
        }
    };

    schemas["Key"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Key press command. Element text is the key name (PLAY, PAUSE, VOLUME_UP, VOLUME_DOWN, MUTE, POWER, PRESET_1-6, etc.).",
        Xml = new OpenApiXml { Name = "key" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["state"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Key state: press or release", Xml = new OpenApiXml { Attribute = true } },
            ["sender"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Sender identifier (e.g. Gabbo)", Xml = new OpenApiXml { Attribute = true } },
        }
    };

    schemas["VolumeSet"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Volume set command. Element text is the target volume (0-100).",
        Xml = new OpenApiXml { Name = "volume" },
        Properties = new Dictionary<string, IOpenApiSchema>()
    };

    schemas["BassSet"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Bass set command. Element text is the target bass (-9 to 0).",
        Xml = new OpenApiXml { Name = "bass" },
        Properties = new Dictionary<string, IOpenApiSchema>()
    };

    schemas["PresetStore"] = new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        Description = "Store a content item into a preset slot.",
        Xml = new OpenApiXml { Name = "preset" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["id"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Description = "Preset slot (1-6)", Xml = new OpenApiXml { Attribute = true } },
            ["ContentItem"] = new OpenApiSchema { Type = JsonSchemaType.Object, Description = "Content item to store (see ContentItem schema)" },
        },
        Required = new HashSet<string> { "id", "ContentItem" }
    };

    return schemas;
}

record OperationSchemaMapping(
    string? ResponseSchemaRef,
    string? RequestSchemaRef,
    string? ResponseExample = null,
    string? RequestExample = null);

