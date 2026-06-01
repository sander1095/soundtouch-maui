using System.Text;
using System.Text.Json.Serialization;

namespace SoundTouchMaui.Models;

// JSON shape returned by radio-browser.info's public API.
// Only the fields we use are mapped.
public class RadioBrowserStation
{
    // The SoundTouch firmware on AfterTouch-managed speakers is configured
    // (via the local Marge/BMX shim that runs on the speaker itself) to
    // resolve LOCAL_INTERNET_RADIO content items whose location points at
    // its own loopback proxy. soundtouch-service exposes /custom/v1/playback
    // there: it base64-decodes the URL, builds a BMX custom stream response
    // and the speaker plays the actual stream. MAUI never has to talk to
    // the service directly — it just constructs the URL the speaker will
    // dial out to from its loopback. See src/SoundTouch/pkg/service/handlers/
    // handlers_bmx_custom.go and cmd/soundtouch-cli/cmd_source.go.
    public const string CustomPlaybackProxyBase = "http://localhost:8000";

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

    // The location MAUI must send to /select for RadioBrowser stations:
    // a URL on the speaker's local soundtouch-service proxy that wraps the
    // base64-encoded real stream URL. The /select itself uses
    // source="LOCAL_INTERNET_RADIO" — see BrowseViewModel.
    public string PlaybackLocation => BuildCustomPlaybackUrl(StreamUrl, Name, Favicon);

    public static string BuildCustomPlaybackUrl(
        string streamUrl,
        string? name = null,
        string? imageUrl = null
    )
    {
        var encoded = EncodeBase64Url(streamUrl ?? string.Empty);
        var location = $"{CustomPlaybackProxyBase}/custom/v1/playback/{encoded}";

        var query = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(name))
        {
            query.Append("name=").Append(Uri.EscapeDataString(name));
        }
        if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            if (query.Length > 0)
                query.Append('&');
            query.Append("imageUrl=").Append(Uri.EscapeDataString(imageUrl));
        }
        if (query.Length > 0)
        {
            location += "?" + query;
        }

        return location;
    }

    // URL-safe base64 alphabet WITH `=` padding, because soundtouch-service's
    // base64.URLEncoding decoder is strict about padding. Stripping the `=`
    // makes the decode fall through to literal URL-path-unescape, which then
    // hands the speaker a non-URL "streamUrl" and the speaker enters
    // INVALID_SOURCE. Verified by hitting /custom/v1/playback/ directly with
    // and without padding — only padded inputs return a real streamUrl.
    private static string EncodeBase64Url(string raw) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)).Replace('+', '-').Replace('/', '_');

    public string Subtitle
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(Country))
                parts.Add(Country);
            if (Bitrate > 0)
                parts.Add($"{Bitrate} kbps");
            if (!string.IsNullOrEmpty(Codec))
                parts.Add(Codec);
            return string.Join(" · ", parts);
        }
    }
}
