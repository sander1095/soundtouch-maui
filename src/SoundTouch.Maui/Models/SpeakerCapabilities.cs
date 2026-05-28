namespace SoundTouchMaui.Models;

// Describes what stream formats the speaker can play via /select for the
// URL / TUNEIN content sources. Internet-radio playback caps are uniform
// across the Bose SoundTouch product line — they all run the same SCM
// firmware — but the catalog is structured per device type so anything
// we discover later (e.g. a model that gains/loses a codec) can be
// expressed as a per-type override.
public sealed record SpeakerCapabilities(
    IReadOnlyCollection<string> SupportedCodecs,
    bool SupportsHls,
    bool SupportsIndirectPlaylists)
{
    // Direct ICY/Shoutcast streams in these codecs are what the SoundTouch
    // firmware reliably plays via a stationurl /select. HLS (m3u8) and
    // playlist files (.pls, .m3u) are not honored — observed across
    // SoundTouch 10/20/30/300/Portable.
    public static readonly SpeakerCapabilities Default = new(
        SupportedCodecs: new[] { "MP3", "AAC", "AAC+", "OGG" },
        SupportsHls: false,
        SupportsIndirectPlaylists: false);

    public bool SupportsCodec(string? codec)
    {
        if (string.IsNullOrWhiteSpace(codec))
        {
            // RadioBrowser sometimes omits codec on broken/legacy entries.
            // We can't verify, so we don't preemptively drop those — the
            // preflight + post-select monitor still cover us.
            return true;
        }

        foreach (var supported in SupportedCodecs)
        {
            if (codec.Contains(supported, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

public static class SpeakerCapabilitiesCatalog
{
    // Map keyed on substrings of the <type> element returned by /info.
    // Bose ships device-type strings like "SoundTouch 10", "SoundTouch 20",
    // "SoundTouch 30", "SoundTouch 300", "SoundTouch Portable", "SoundTouch
    // Wave SoundTouch IV", etc. Each entry below is a *substring* check, so
    // "SoundTouch 20 II" matches the "SoundTouch 20" prefix entry.
    private static readonly IReadOnlyList<(string MatchSubstring, SpeakerCapabilities Caps)> _byType =
    [
        ("SoundTouch 10",       SpeakerCapabilities.Default),
        ("SoundTouch 20",       SpeakerCapabilities.Default),
        ("SoundTouch 30",       SpeakerCapabilities.Default),
        ("SoundTouch 300",      SpeakerCapabilities.Default),
        ("SoundTouch Portable", SpeakerCapabilities.Default),
        ("SoundTouch Wave",     SpeakerCapabilities.Default),
        ("SoundTouch SA-",      SpeakerCapabilities.Default),
        ("SoundTouch Wireless", SpeakerCapabilities.Default),
        ("SoundTouch SoundBar", SpeakerCapabilities.Default),
    ];

    public static SpeakerCapabilities For(string? deviceType)
    {
        if (string.IsNullOrWhiteSpace(deviceType))
        {
            return SpeakerCapabilities.Default;
        }

        foreach (var (match, caps) in _byType)
        {
            if (deviceType.Contains(match, StringComparison.OrdinalIgnoreCase))
            {
                return caps;
            }
        }

        // Unknown device — fall back to the conservative defaults so we
        // still preflight, instead of silently bypassing all checks.
        return SpeakerCapabilities.Default;
    }
}
