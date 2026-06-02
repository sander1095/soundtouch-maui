using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class ArtworkUrlNormalizerTests
{
    [Theory]
    [InlineData(
        "http://cdn-profiles.tunein.com/p123/images/logoq.png",
        "https://cdn-profiles.tunein.com/p123/images/logoq.png"
    )]
    [InlineData(
        "http://cdn-radiotime-logos.tunein.com/s31568q.png",
        "https://cdn-radiotime-logos.tunein.com/s31568q.png"
    )]
    [InlineData("http://opml.radiotime.com/logo.png", "https://opml.radiotime.com/logo.png")]
    public void Normalize_ShouldUpgradeKnownTuneInHosts(string input, string expected)
    {
        var actual = ArtworkUrlNormalizer.Normalize(input);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("https://cdn-profiles.tunein.com/p123/images/logoq.png")]
    [InlineData("http://192.168.178.31/image")]
    [InlineData("not-a-url")]
    [InlineData("")]
    public void Normalize_ShouldLeaveOtherUrlsAlone(string input)
    {
        var actual = ArtworkUrlNormalizer.Normalize(input);

        Assert.Equal(input, actual);
    }
}
