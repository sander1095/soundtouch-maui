using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

public sealed class WebSocketManager
{
    public const string SubProtocol = "gabbo";

    private readonly ConcurrentDictionary<Guid, WebSocket> _connections = new();
    private readonly SemaphoreSlim _broadcastLock = new(1, 1);
    private readonly ILogger<WebSocketManager> _logger;

    public WebSocketManager(ILogger<WebSocketManager> logger)
    {
        _logger = logger;
    }

    public async Task HandleConnectionAsync(WebSocket socket, CancellationToken ct)
    {
        var connectionId = Guid.NewGuid();
        _connections[connectionId] = socket;
        _logger.LogInformation(
            "WebSocket connected: {ConnectionId} ({Count} clients)",
            connectionId,
            _connections.Count
        );

        try
        {
            await ReceiveUntilClosedAsync(socket, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (WebSocketException ex)
        {
            _logger.LogDebug(
                ex,
                "WebSocket receive loop ended unexpectedly for {ConnectionId}",
                connectionId
            );
        }
        finally
        {
            _connections.TryRemove(connectionId, out _);

            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    await socket.CloseAsync(
                        WebSocketCloseStatus.NormalClosure,
                        "bye",
                        CancellationToken.None
                    );
                }
                catch (WebSocketException) { }
            }

            socket.Dispose();
            _logger.LogInformation(
                "WebSocket disconnected: {ConnectionId} ({Count} clients)",
                connectionId,
                _connections.Count
            );
        }
    }

    public async Task BroadcastAsync(SpeakerUpdate update, CancellationToken ct = default)
    {
        if (!update.HasChanges || _connections.IsEmpty)
        {
            return;
        }

        var xml = BuildUpdateMessage(update);
        var bytes = Encoding.UTF8.GetBytes(xml);

        await _broadcastLock.WaitAsync(ct);
        try
        {
            foreach (var connection in _connections.ToArray())
            {
                if (connection.Value.State != WebSocketState.Open)
                {
                    _connections.TryRemove(connection.Key, out _);
                    continue;
                }

                try
                {
                    await connection.Value.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
                }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
                {
                    _connections.TryRemove(connection.Key, out _);
                    connection.Value.Dispose();
                    _logger.LogDebug(
                        ex,
                        "Failed to broadcast update to {ConnectionId}",
                        connection.Key
                    );
                }
            }
        }
        finally
        {
            _broadcastLock.Release();
        }
    }

    private static string BuildUpdateMessage(SpeakerUpdate update)
    {
        var builder = new StringBuilder();
        builder.Append("<updates deviceID=\"").Append(SpeakerState.DeviceId).Append("\">");

        AppendUpdate(builder, "volumeUpdated", update.VolumeXml);
        AppendUpdate(builder, "bassUpdated", update.BassXml);
        AppendUpdate(builder, "nowPlayingUpdated", update.NowPlayingXml);
        AppendUpdate(builder, "presetsUpdated", update.PresetsXml);
        AppendUpdate(builder, "recentsUpdated", update.RecentsXml);

        builder.Append("</updates>");
        return builder.ToString();
    }

    private static void AppendUpdate(StringBuilder builder, string wrapperElement, string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return;
        }

        builder
            .Append('<')
            .Append(wrapperElement)
            .Append('>')
            .Append(body)
            .Append("</")
            .Append(wrapperElement)
            .Append('>');
    }

    private static async Task ReceiveUntilClosedAsync(WebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[1024];

        while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            while (!result.EndOfMessage && socket.State == WebSocketState.Open)
            {
                result = await socket.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }
            }
        }
    }
}
