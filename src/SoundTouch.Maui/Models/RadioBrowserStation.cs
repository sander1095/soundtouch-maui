using System.Text.Json.Serialization;

namespace SoundTouchMaui.Models;

// JSON shape returned by radio-browser.info's public API.
// Only the fields we use are mapped.
public class RadioBrowserStation
{
    private const string RadioBrowserPlaybackBase = "https://all.api.radio-browser.info";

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

    public string StreamUrl => string.IsNullOrEmpty(UrlResolved) ? Url : UrlResolved;

    public string PlaybackLocation =>
        string.IsNullOrWhiteSpace(StationUuid)
            ? StreamUrl
            : $"{RadioBrowserPlaybackBase}/soundtouch/stations/byuuid/{Uri.EscapeDataString(StationUuid)}";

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
