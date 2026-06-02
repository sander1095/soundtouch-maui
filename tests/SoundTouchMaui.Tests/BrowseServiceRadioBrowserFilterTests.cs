using SoundTouchMaui.Models;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class BrowseServiceRadioBrowserFilterTests
{
    [Fact]
    public void FilterCompatibleRadioBrowserStations_DropsHlsStations()
    {
        var stations = new List<RadioBrowserStation>
        {
            new()
            {
                Name = "MP3 stream",
                Url = "https://stream.example.com/live.mp3",
                UrlResolved = "https://stream.example.com/live.mp3",
                Codec = "MP3",
            },
            new()
            {
                Name = "HLS stream",
                Url = "http://bbc.example.com/live.m3u8",
                UrlResolved = "http://bbc.example.com/live.m3u8",
                Codec = "AAC",
                Hls = 1,
            },
            new()
            {
                Name = "AAC stream",
                Url = "https://stream.example.com/aac",
                UrlResolved = "https://stream.example.com/aac",
                Codec = "AAC",
            },
        };

        var filtered = BrowseService.FilterCompatibleRadioBrowserStations(
            stations,
            SpeakerCapabilities.Default,
            limit: 10
        );

        Assert.Equal(2, filtered.Count);
        Assert.DoesNotContain(filtered, s => s.Name == "HLS stream");
    }

    [Fact]
    public void FilterCompatibleRadioBrowserStations_DropsM3u8ByExtension_EvenWithoutHlsFlag()
    {
        var stations = new List<RadioBrowserStation>
        {
            new()
            {
                Name = "Disguised HLS",
                Url = "http://example.com/live.m3u8",
                UrlResolved = "http://example.com/live.m3u8",
                Codec = "AAC",
                Hls = 0,
            },
        };

        var filtered = BrowseService.FilterCompatibleRadioBrowserStations(
            stations,
            SpeakerCapabilities.Default,
            limit: 10
        );

        Assert.Empty(filtered);
    }

    [Fact]
    public void FilterCompatibleRadioBrowserStations_DropsIndirectPlaylists()
    {
        var stations = new List<RadioBrowserStation>
        {
            new()
            {
                Name = "PLS",
                Url = "http://example.com/live.pls",
                UrlResolved = "http://example.com/live.pls",
                Codec = "MP3",
            },
            new()
            {
                Name = "M3U",
                Url = "http://example.com/live.m3u",
                UrlResolved = "http://example.com/live.m3u",
                Codec = "MP3",
            },
            new()
            {
                Name = "Direct",
                Url = "http://example.com/live.mp3",
                UrlResolved = "http://example.com/live.mp3",
                Codec = "MP3",
            },
        };

        var filtered = BrowseService.FilterCompatibleRadioBrowserStations(
            stations,
            SpeakerCapabilities.Default,
            limit: 10
        );

        Assert.Single(filtered);
        Assert.Equal("Direct", filtered[0].Name);
    }

    [Fact]
    public void FilterCompatibleRadioBrowserStations_DropsUnsupportedCodecs()
    {
        var stations = new List<RadioBrowserStation>
        {
            new()
            {
                Name = "FLAC",
                Url = "http://example.com/live.flac",
                UrlResolved = "http://example.com/live.flac",
                Codec = "FLAC",
            },
            new()
            {
                Name = "WMA",
                Url = "http://example.com/live.wma",
                UrlResolved = "http://example.com/live.wma",
                Codec = "WMA",
            },
            new()
            {
                Name = "MP3",
                Url = "http://example.com/live.mp3",
                UrlResolved = "http://example.com/live.mp3",
                Codec = "MP3",
            },
        };

        var filtered = BrowseService.FilterCompatibleRadioBrowserStations(
            stations,
            SpeakerCapabilities.Default,
            limit: 10
        );

        Assert.Single(filtered);
        Assert.Equal("MP3", filtered[0].Name);
    }

    [Fact]
    public void FilterCompatibleRadioBrowserStations_RespectsLimit()
    {
        var stations = Enumerable
            .Range(0, 20)
            .Select(i => new RadioBrowserStation
            {
                Name = $"S{i}",
                Url = $"http://example.com/s{i}.mp3",
                UrlResolved = $"http://example.com/s{i}.mp3",
                Codec = "MP3",
            })
            .ToList();

        var filtered = BrowseService.FilterCompatibleRadioBrowserStations(
            stations,
            SpeakerCapabilities.Default,
            limit: 5
        );

        Assert.Equal(5, filtered.Count);
    }
}
