using System.Net.WebSockets;
using System.Text;
using System.Xml.Serialization;
using Microsoft.Extensions.Logging;
using SoundTouchMaui.Models;

namespace SoundTouchMaui.Services;

/// <summary>
/// Maintains a persistent WebSocket connection to the Bose SoundTouch speaker
/// on port 8080 using the "gabbo" subprotocol. The speaker pushes XML
/// &lt;updates&gt; messages whenever volume, now-playing, bass, presets, recents,
/// or connection state change — enabling real-time UI sync without polling.
/// </summary>
public sealed class SoundTouchWebSocket : IDisposable
{
    private const int WebSocketPort = 8080;
    private const string SubProtocol = "gabbo";
    private const int ReconnectDelayMs = 5000;
    private const int ReceiveBufferSize = 4096;

    private readonly ILogger<SoundTouchWebSocket> _logger;
    private ClientWebSocket? _ws;
    private CancellationTokenSource? _cts;
    private string _host = string.Empty;
    private bool _disposed;

    /// <summary>Fired when a volume update arrives from the speaker.</summary>
    public event Action<Volume>? VolumeUpdated;

    /// <summary>Fired when now-playing state changes on the speaker.</summary>
    public event Action<NowPlaying>? NowPlayingUpdated;

    /// <summary>Fired when the bass level changes on the speaker.</summary>
    public event Action<Bass>? BassUpdated;

    /// <summary>Fired when presets are updated on the speaker.</summary>
    public event Action? PresetsUpdated;

    /// <summary>Fired when the recent-items list changes on the speaker.</summary>
    public event Action? RecentsUpdated;

    /// <summary>Fired when the WebSocket connection state changes.</summary>
    public event Action<bool>? ConnectionChanged;

    public bool IsConnected => _ws?.State == WebSocketState.Open;
    public string Host => _host;

    public SoundTouchWebSocket(ILogger<SoundTouchWebSocket> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Opens the WebSocket to the given speaker host. Safe to call repeatedly —
    /// disconnects any existing connection first.
    /// </summary>
    public async Task ConnectAsync(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Host is required", nameof(host));

        await DisconnectAsync();

        _host = host.Trim();
        _cts = new CancellationTokenSource();
        _ = RunAsync(_cts.Token);

        // Give the initial connect a brief moment to establish
        await Task.Delay(200);
    }

    /// <summary>Cleanly closes the WebSocket and stops the read loop.</summary>
    public async Task DisconnectAsync()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync();
            _cts.Dispose();
            _cts = null;
        }

        if (_ws is not null)
        {
            if (_ws.State == WebSocketState.Open)
            {
                try
                {
                    await _ws.CloseAsync(
                        WebSocketCloseStatus.NormalClosure,
                        "bye",
                        CancellationToken.None
                    );
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(
                        ex,
                        "WebSocket close failed while disconnecting from {Host}",
                        _host
                    );
                }
            }
            _ws.Dispose();
            _ws = null;
        }

        ConnectionChanged?.Invoke(false);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                _ws?.Dispose();
                _ws = new ClientWebSocket();
                _ws.Options.AddSubProtocol(SubProtocol);

                var uri = new Uri($"ws://{_host}:{WebSocketPort}/");
                _logger.LogDebug("WebSocket connecting to {Uri}", uri);

                await _ws.ConnectAsync(uri, ct);
                _logger.LogInformation("WebSocket connected to {Host}", _host);
                ConnectionChanged?.Invoke(true);

                await ReadLoopAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "WebSocket connection lost; reconnecting in {Delay}ms",
                    ReconnectDelayMs
                );
                ConnectionChanged?.Invoke(false);
            }

            if (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(ReconnectDelayMs, ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        ConnectionChanged?.Invoke(false);
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[ReceiveBufferSize];
        var messageBuffer = new StringBuilder();

        while (_ws?.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            WebSocketReceiveResult result;
            messageBuffer.Clear();

            do
            {
                result = await _ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    _logger.LogDebug("WebSocket closed by speaker at {Host}", _host);
                    return;
                }

                messageBuffer.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            } while (!result.EndOfMessage);

            if (result.MessageType == WebSocketMessageType.Text)
            {
                var xml = messageBuffer.ToString();
                ProcessMessage(xml);
            }
        }
    }

    private void ProcessMessage(string xml)
    {
        // Only process <updates ...> messages; ignore SDK info, user activity, etc.
        if (!xml.Contains("<updates", StringComparison.Ordinal))
            return;

        try
        {
            var updates = DeserializeXml<SpeakerUpdates>(xml);
            DispatchUpdates(updates);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to parse WebSocket update");
        }
    }

    private void DispatchUpdates(SpeakerUpdates updates)
    {
        if (updates.VolumeUpdated?.Volume is { } vol)
        {
            _logger.LogDebug(
                "WS volume: actual={Actual} target={Target}",
                vol.ActualVolume,
                vol.TargetVolume
            );
            VolumeUpdated?.Invoke(vol);
        }

        if (updates.NowPlayingUpdated?.NowPlaying is { } np)
        {
            _logger.LogDebug("WS nowPlaying: source={Source}", np.Source);
            NowPlayingUpdated?.Invoke(np);
        }

        if (updates.BassUpdated?.Bass is { } bass)
        {
            _logger.LogDebug("WS bass: actual={Actual}", bass.ActualBass);
            BassUpdated?.Invoke(bass);
        }

        if (updates.PresetsUpdated is not null)
        {
            _logger.LogDebug("WS presets updated");
            PresetsUpdated?.Invoke();
        }

        if (updates.RecentsUpdated is not null)
        {
            _logger.LogDebug("WS recents updated");
            RecentsUpdated?.Invoke();
        }
    }

    private static T DeserializeXml<T>(string xml)
    {
        var serializer = new XmlSerializer(typeof(T));
        using var reader = new StringReader(xml);
        var obj =
            serializer.Deserialize(reader)
            ?? throw new InvalidOperationException($"Failed to deserialize {typeof(T).Name}");
        return (T)obj;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _cts?.Cancel();
        _cts?.Dispose();
        _ws?.Dispose();
    }
}
