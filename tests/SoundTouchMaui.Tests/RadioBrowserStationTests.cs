using SoundTouchMaui.Models;

namespace SoundTouchMaui.Tests;

public sealed class RadioBrowserStationTests
{
    [Fact]
    public void PlaybackLocation_ShouldUseResolvedStreamUrl()
    {
        var station = new RadioBrowserStation
        {
            StationUuid = "123-456",
            Url = "https://stream.example.com/raw",
            UrlResolved = "https://stream.example.com/resolved",
        };

        // The phantom /soundtouch/stations/byuuid/{uuid} path on
        // all.api.radio-browser.info returns 404 — the speaker needs the
        // direct stream URL.
        Assert.Equal("https://stream.example.com/resolved", station.PlaybackLocation);
    }

    [Fact]
    public void PlaybackLocation_ShouldFallBackToUrl_WhenResolvedMissing()
    {
        var station = new RadioBrowserStation
        {
            StationUuid = "123-456",
            Url = "https://stream.example.com/raw",
        };

        Assert.Equal("https://stream.example.com/raw", station.PlaybackLocation);
    }
}
