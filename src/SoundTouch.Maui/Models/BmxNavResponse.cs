using System.Text.Json.Serialization;

namespace SoundTouchMaui.Models;

// JSON shape returned by the speaker's soundtouch-service for
// /bmx/tunein/v1/search and /bmx/tunein/v1/navigate. Only the
// fields we render are mapped — extra fields are ignored.

public class BmxNavResponse
{
    [JsonPropertyName("_links")]
    public BmxLinks? Links { get; set; }

    // Nullable: the speaker can return `"bmx_sections": null` or omit the
    // field entirely for some navigate nodes. Callers must null-check.
    [JsonPropertyName("bmx_sections")]
    public List<BmxSection>? Sections { get; set; }
}

public class BmxSection
{
    [JsonPropertyName("_links")]
    public BmxLinks? Links { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    // Nullable: some sections (e.g. Berlin / local-area nodes) include a
    // section with a null items array.
    [JsonPropertyName("items")]
    public List<BmxItem>? Items { get; set; }
}

public class BmxItem
{
    [JsonPropertyName("_links")]
    public BmxLinks? Links { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("subtitle")]
    public string? Subtitle { get; set; }

    [JsonPropertyName("imageUrl")]
    public string? ImageUrl { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    public string? PlaybackHref => Links?.BmxPlayback?.Href;
    public string? PlaybackType => Links?.BmxPlayback?.Type;
    public string? NavigateHref => Links?.BmxNavigate?.Href;

    public bool IsPlayable => !string.IsNullOrEmpty(PlaybackHref);
    public bool IsNavigable => !string.IsNullOrEmpty(NavigateHref);
}

public class BmxLinks
{
    [JsonPropertyName("self")]
    public BmxLink? Self { get; set; }

    [JsonPropertyName("bmx_navigate")]
    public BmxLink? BmxNavigate { get; set; }

    [JsonPropertyName("bmx_playback")]
    public BmxLink? BmxPlayback { get; set; }

    [JsonPropertyName("bmx_next")]
    public BmxLink? BmxNext { get; set; }

    [JsonPropertyName("bmx_search")]
    public BmxLink? BmxSearch { get; set; }
}

public class BmxLink
{
    [JsonPropertyName("href")]
    public string Href { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("templated")]
    public bool Templated { get; set; }
}
