using System.Net.Http;
using System.Text;
using System.Xml.Serialization;
using Microsoft.Extensions.Logging;
using SoundTouchMaui.Models;

namespace SoundTouchMaui.Services;

public class SoundTouchClient
{
    public const string HttpClientName = "soundtouch-speaker";

    private readonly HttpClient _http;
    private readonly ILogger<SoundTouchClient> _logger;
    private string _baseUrl;

    public SoundTouchClient(IHttpClientFactory httpFactory, ILogger<SoundTouchClient> logger)
    {
        _http = httpFactory.CreateClient(HttpClientName);
        _logger = logger;
        _baseUrl = string.Empty;
    }

    public string BaseUrl => _baseUrl;

    public void Configure(string host, int port)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Host is required", nameof(host));
        if (port <= 0 || port > 65535)
            throw new ArgumentException("Port must be 1-65535", nameof(port));
        _baseUrl = $"http://{host}:{port}";
    }

    public async Task<SpeakerInfo> GetInfoAsync(CancellationToken ct = default) =>
        await GetXmlAsync<SpeakerInfo>("/info", ct);

    public async Task<NowPlaying> GetNowPlayingAsync(CancellationToken ct = default) =>
        await GetXmlAsync<NowPlaying>("/now_playing", ct);

    public async Task<Volume> GetVolumeAsync(CancellationToken ct = default) =>
        await GetXmlAsync<Volume>("/volume", ct);

    public async Task<Bass> GetBassAsync(CancellationToken ct = default) =>
        await GetXmlAsync<Bass>("/bass", ct);

    public async Task<BassCapabilities> GetBassCapabilitiesAsync(CancellationToken ct = default) =>
        await GetXmlAsync<BassCapabilities>("/bassCapabilities", ct);

    public async Task<Presets> GetPresetsAsync(CancellationToken ct = default) =>
        await GetXmlAsync<Presets>("/presets", ct);

    public async Task<Sources> GetSourcesAsync(CancellationToken ct = default) =>
        await GetXmlAsync<Sources>("/sources", ct);

    public async Task<Recents> GetRecentsAsync(CancellationToken ct = default) =>
        await GetXmlAsync<Recents>("/recents", ct);

    public Task SendKeyAsync(string key, CancellationToken ct = default) =>
        SendKeyPressReleaseAsync(key, ct);

    public Task PlayAsync(CancellationToken ct = default) => SendKeyAsync(Keys.Play, ct);

    public Task PauseAsync(CancellationToken ct = default) => SendKeyAsync(Keys.Pause, ct);

    public Task PlayPauseAsync(CancellationToken ct = default) => SendKeyAsync(Keys.PlayPause, ct);

    public Task StopAsync(CancellationToken ct = default) => SendKeyAsync(Keys.Stop, ct);

    public Task NextTrackAsync(CancellationToken ct = default) => SendKeyAsync(Keys.NextTrack, ct);

    public Task PrevTrackAsync(CancellationToken ct = default) => SendKeyAsync(Keys.PrevTrack, ct);

    public Task MuteAsync(CancellationToken ct = default) => SendKeyAsync(Keys.Mute, ct);

    public Task PowerAsync(CancellationToken ct = default) => SendKeyAsync(Keys.Power, ct);

    public Task VolumeUpAsync(CancellationToken ct = default) => SendKeyAsync(Keys.VolumeUp, ct);

    public Task VolumeDownAsync(CancellationToken ct = default) =>
        SendKeyAsync(Keys.VolumeDown, ct);

    public Task SelectPresetAsync(int presetNumber, CancellationToken ct = default)
    {
        var key = presetNumber switch
        {
            1 => Keys.Preset1,
            2 => Keys.Preset2,
            3 => Keys.Preset3,
            4 => Keys.Preset4,
            5 => Keys.Preset5,
            6 => Keys.Preset6,
            _ => throw new ArgumentException($"Preset must be 1-6, got {presetNumber}"),
        };
        return SendKeyAsync(key, ct);
    }

    public async Task SetVolumeAsync(int level, CancellationToken ct = default)
    {
        if (level < 0 || level > 100)
            throw new ArgumentException($"Volume must be 0-100, got {level}");
        var xml = $"<volume>{level}</volume>";
        await PostXmlAsync("/volume", xml, ct);
    }

    public async Task SetBassAsync(int level, CancellationToken ct = default)
    {
        if (level < -9 || level > 0)
            throw new ArgumentException($"Bass must be -9..0, got {level}");
        var xml = $"<bass>{level}</bass>";
        await PostXmlAsync("/bass", xml, ct);
    }

    public async Task SelectSourceAsync(
        string source,
        string? sourceAccount = null,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(source))
            throw new ArgumentException("Source is required", nameof(source));

        var account = sourceAccount ?? string.Empty;
        var xml =
            $"<ContentItem source=\"{Escape(source)}\" sourceAccount=\"{Escape(account)}\" isPresetable=\"true\"><itemName>{Escape(source)}</itemName></ContentItem>";
        await PostXmlAsync("/select", xml, ct);
    }

    // Play an arbitrary content item — used by the TuneIn / RadioBrowser
    // browser. The speaker fetches the stream from `location`.
    public async Task SelectContentItemAsync(
        string source,
        string type,
        string location,
        string itemName,
        string? sourceAccount = null,
        string? containerArt = null,
        bool isPresetable = true,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(source))
            throw new ArgumentException("Source required", nameof(source));
        if (string.IsNullOrWhiteSpace(location))
            throw new ArgumentException("Location required", nameof(location));

        var account = sourceAccount ?? string.Empty;
        var art = containerArt ?? string.Empty;
        var sb = new System.Text.StringBuilder();
        sb.Append("<ContentItem");
        sb.Append($" source=\"{Escape(source)}\"");
        if (!string.IsNullOrEmpty(type))
            sb.Append($" type=\"{Escape(type)}\"");
        sb.Append($" location=\"{Escape(location)}\"");
        sb.Append($" sourceAccount=\"{Escape(account)}\"");
        sb.Append($" isPresetable=\"{(isPresetable ? "true" : "false")}\"");
        sb.Append('>');
        sb.Append($"<itemName>{Escape(itemName)}</itemName>");
        if (!string.IsNullOrEmpty(art))
            sb.Append($"<containerArt>{Escape(art)}</containerArt>");
        sb.Append("</ContentItem>");
        await PostXmlAsync("/select", sb.ToString(), ct);
    }

    // Polls /now_playing for a few seconds after a /select to verify the
    // speaker actually accepted the stream rather than silently drifting
    // into INVALID_SOURCE. Preflights catch most known-bad inputs; this is
    // the defense-in-depth that always gives the user feedback when the
    // speaker rejected what we sent.
    public async Task<PlaybackOutcome> WaitForPlaybackOutcomeAsync(
        TimeSpan? timeout = null,
        CancellationToken ct = default
    )
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        var poll = TimeSpan.FromMilliseconds(500);
        NowPlaying? last = null;

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                last = await GetNowPlayingAsync(ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                _logger.LogDebug(
                    ex,
                    "Speaker /now_playing poll failed during playback verification."
                );
                await Task.Delay(poll, ct);
                continue;
            }

            var source = last.Source ?? string.Empty;

            if (string.Equals(source, "INVALID_SOURCE", StringComparison.OrdinalIgnoreCase))
            {
                return new PlaybackOutcome(
                    PlaybackOutcomeKind.InvalidSource,
                    source,
                    last.PlayStatus
                );
            }

            if (
                string.Equals(last.PlayStatus, "PLAY_STATE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(
                    last.PlayStatus,
                    "BUFFERING_STATE",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                return new PlaybackOutcome(PlaybackOutcomeKind.Accepted, source, last.PlayStatus);
            }

            await Task.Delay(poll, ct);
        }

        return new PlaybackOutcome(
            PlaybackOutcomeKind.Timeout,
            last?.Source ?? string.Empty,
            last?.PlayStatus ?? string.Empty
        );
    }

    // Saves the given ContentItem to a preset slot (1..6). Mirrors the
    // /storePreset endpoint used by soundtouch-web's StorePreset wrapper.
    // The speaker rejects non-presetable items, so callers should check
    // ContentItem.IsPresetable before invoking.
    public async Task StorePresetAsync(
        int presetId,
        Models.ContentItem item,
        CancellationToken ct = default
    )
    {
        if (presetId < 1 || presetId > 6)
            throw new ArgumentOutOfRangeException(nameof(presetId), "Preset must be 1..6");
        if (item is null)
            throw new ArgumentNullException(nameof(item));
        if (string.IsNullOrWhiteSpace(item.Location))
            throw new ArgumentException("ContentItem.Location is required to store as preset.");

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sb = new System.Text.StringBuilder();
        sb.Append($"<preset id=\"{presetId}\" createdOn=\"{now}\" updatedOn=\"{now}\">");
        sb.Append("<ContentItem");
        if (!string.IsNullOrEmpty(item.Source))
            sb.Append($" source=\"{Escape(item.Source)}\"");
        if (!string.IsNullOrEmpty(item.Type))
            sb.Append($" type=\"{Escape(item.Type)}\"");
        if (!string.IsNullOrEmpty(item.Location))
            sb.Append($" location=\"{Escape(item.Location)}\"");
        if (!string.IsNullOrEmpty(item.SourceAccount))
            sb.Append($" sourceAccount=\"{Escape(item.SourceAccount)}\"");
        sb.Append(" isPresetable=\"true\"");
        sb.Append('>');
        if (!string.IsNullOrEmpty(item.ItemName))
            sb.Append($"<itemName>{Escape(item.ItemName)}</itemName>");
        if (!string.IsNullOrEmpty(item.ContainerArt))
            sb.Append($"<containerArt>{Escape(item.ContainerArt)}</containerArt>");
        sb.Append("</ContentItem></preset>");
        await PostXmlAsync("/storePreset", sb.ToString(), ct);
    }

    private async Task SendKeyPressReleaseAsync(string keyValue, CancellationToken ct)
    {
        var press = $"<key state=\"press\" sender=\"Gabbo\">{Escape(keyValue)}</key>";
        var release = $"<key state=\"release\" sender=\"Gabbo\">{Escape(keyValue)}</key>";
        await PostXmlAsync("/key", press, ct);
        await PostXmlAsync("/key", release, ct);
    }

    private async Task<T> GetXmlAsync<T>(string path, CancellationToken ct)
    {
        EnsureConfigured();
        using var resp = await _http.GetAsync(_baseUrl + path, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync(ct);
        return DeserializeXml<T>(body);
    }

    private async Task PostXmlAsync(string path, string xml, CancellationToken ct)
    {
        EnsureConfigured();
        using var content = new StringContent(xml, Encoding.UTF8, "application/xml");
        using var resp = await _http.PostAsync(_baseUrl + path, content, ct);
        resp.EnsureSuccessStatusCode();
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrEmpty(_baseUrl))
            throw new InvalidOperationException(
                "SoundTouchClient not configured. Call Configure(host, port) first."
            );
    }

    private static T DeserializeXml<T>(string xml)
    {
        var serializer = new XmlSerializer(typeof(T));
        using var reader = new StringReader(xml);
        var obj =
            serializer.Deserialize(reader)
            ?? throw new InvalidOperationException(
                $"Failed to deserialize {typeof(T).Name} from XML."
            );
        return (T)obj;
    }

    private static string Escape(string s) =>
        s.Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&apos;");
}

public enum PlaybackOutcomeKind
{
    Accepted,
    InvalidSource,
    Timeout,
}

public sealed record PlaybackOutcome(PlaybackOutcomeKind Kind, string Source, string PlayStatus);
