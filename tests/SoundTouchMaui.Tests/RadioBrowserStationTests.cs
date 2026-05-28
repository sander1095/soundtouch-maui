using SoundTouchMaui.Models;

namespace SoundTouchMaui.Tests;

public sealed class RadioBrowserStationTests
{
    [Fact]
    public void PlaybackLocation_ShouldPreferSoundTouchStationUuidEndpoint()
    {
        var station = new RadioBrowserStation
        {
            StationUuid = "123-456",
            Url = "https://stream.example.com/raw",
            UrlResolved = "https://stream.example.com/resolved",
        };

        Assert.Equal(
            "https://all.api.radio-browser.info/soundtouch/stations/byuuid/123-456",
            station.PlaybackLocation);
    }

    [Fact]
    public void PlaybackLocation_ShouldFallBackToResolvedStreamUrl_WhenUuidMissing()
    {
        var station = new RadioBrowserStation
        {
            Url = "https://stream.example.com/raw",
            UrlResolved = "https://stream.example.com/resolved",
        };

        Assert.Equal("https://stream.example.com/resolved", station.PlaybackLocation);
    }
}
