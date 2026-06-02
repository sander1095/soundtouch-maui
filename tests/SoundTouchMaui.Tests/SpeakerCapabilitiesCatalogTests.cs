using SoundTouchMaui.Models;

namespace SoundTouchMaui.Tests;

public sealed class SpeakerCapabilitiesCatalogTests
{
    [Theory]
    [InlineData("SoundTouch 10")]
    [InlineData("SoundTouch 20 III")]
    [InlineData("SoundTouch 30")]
    [InlineData("SoundTouch 300")]
    [InlineData("SoundTouch Portable Series II")]
    [InlineData("SoundTouch Wave SoundTouch IV")]
    [InlineData("Bose SoundTouch 20")]
    public void For_KnownSoundTouchModels_ReturnsDefaultCapabilities(string deviceType)
    {
        var caps = SpeakerCapabilitiesCatalog.For(deviceType);

        Assert.False(caps.SupportsHls);
        Assert.False(caps.SupportsIndirectPlaylists);
        Assert.Contains("MP3", caps.SupportedCodecs);
        Assert.Contains("AAC", caps.SupportedCodecs);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Some Future Bose Speaker")]
    public void For_UnknownOrEmpty_FallsBackToDefault(string? deviceType)
    {
        var caps = SpeakerCapabilitiesCatalog.For(deviceType);

        Assert.Same(SpeakerCapabilities.Default, caps);
    }

    [Theory]
    [InlineData("MP3", true)]
    [InlineData("AAC", true)]
    [InlineData("AAC+", true)]
    [InlineData("OGG", true)]
    [InlineData("FLAC", false)]
    [InlineData("WMA", false)]
    public void SupportsCodec_DefaultSpeaker_AcceptsCommonStreamingCodecs(
        string codec,
        bool expected
    )
    {
        Assert.Equal(expected, SpeakerCapabilities.Default.SupportsCodec(codec));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void SupportsCodec_NullOrEmpty_IsPermissive(string? codec)
    {
        // RadioBrowser sometimes omits codec. We don't preemptively drop those —
        // the preflight + post-/select monitor still catch real failures.
        Assert.True(SpeakerCapabilities.Default.SupportsCodec(codec));
    }
}
