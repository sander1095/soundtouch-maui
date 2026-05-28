using System.Text.Json.Serialization;

namespace SoundTouchMaui.Models;

// JSON shape returned by radio-browser.info's public API.
// Only the fields we use are mapped.
public class RadioBrowserStation
{
    [JsonPropertyName("stationuuid")]
    public string StationUuid { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("url_resolved")]
    public string UrlResolved { get; set; } = string.Empty;

    [JsonPropertyName("favicon")]
    public string? Favicon { get; set; }

    [JsonPropertyName("country")]
    public string? Country { get; set; }

    [JsonPropertyName("tags")]
    public string? Tags { get; set; }

    [JsonPropertyName("bitrate")]
    public int Bitrate { get; set; }

    [JsonPropertyName("codec")]
    public string? Codec { get; set; }

    // RadioBrowser sets hls=1 for HLS (m3u8) streams. The SoundTouch speaker
    // cannot play HLS over /select, so we use this for the playback preflight.
    [JsonPropertyName("hls")]
    public int Hls { get; set; }

    public string StreamUrl => string.IsNullOrEmpty(UrlResolved) ? Url : UrlResolved;

    // The SoundTouch /select endpoint streams whatever URL we give it directly.
    // The phantom "/soundtouch/stations/byuuid/..." path on radio-browser.info
    // does not exist on the public API (404) — that path only lived in the
    // old Go soundtouch-service proxy. Using StreamUrl directly is what
    // soundtouch-web does and what the speaker actually needs.
    public string PlaybackLocation => StreamUrl;

    public string Subtitle
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(Country)) parts.Add(Country);
            if (Bitrate > 0) parts.Add($"{Bitrate} kbps");
            if (!string.IsNullOrEmpty(Codec)) parts.Add(Codec);
            return string.Join(" · ", parts);
        }
    }
}
