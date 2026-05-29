using System.Text;
using SoundTouchMaui.Models;

namespace SoundTouchMaui.Tests;

public sealed class RadioBrowserStationTests
{
    [Fact]
    public void PlaybackLocation_ShouldRouteThroughCustomPlaybackProxy()
    {
        var station = new RadioBrowserStation
        {
            Name = "HITRADIO RTL Dresden",
            Url = "https://edge81.radio.hitradio-rtl.de/hrrtl-dresden?aggregator=redirect",
            UrlResolved = "https://edge81.radio.hitradio-rtl.de/hrrtl-dresden?aggregator=redirect",
            Favicon = "https://example.com/art.png",
        };

        var location = station.PlaybackLocation;

        Assert.StartsWith(
            "http://localhost:8000/custom/v1/playback/",
            location);
        Assert.Contains("name=HITRADIO%20RTL%20Dresden", location);
        Assert.Contains("imageUrl=https%3A%2F%2Fexample.com%2Fart.png", location);

        var encoded = location
            .Replace("http://localhost:8000/custom/v1/playback/", "")
            .Split('?')[0];
        var decodedBytes = Convert.FromBase64String(PadBase64Url(encoded));
        var decoded = Encoding.UTF8.GetString(decodedBytes);
        Assert.Equal(station.UrlResolved, decoded);
    }

    [Fact]
    public void PlaybackLocation_ShouldFallBackToUrl_WhenResolvedMissing()
    {
        var station = new RadioBrowserStation
        {
            Url = "https://stream.example.com/raw",
        };

        var encoded = station.PlaybackLocation
            .Replace("http://localhost:8000/custom/v1/playback/", "")
            .Split('?')[0];
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(PadBase64Url(encoded)));
        Assert.Equal("https://stream.example.com/raw", decoded);
    }

    private static string PadBase64Url(string s) =>
        // The encoder includes `=` padding; just swap URL-safe chars back.
        s.Replace('-', '+').Replace('_', '/');

    [Fact]
    public void PlaybackLocation_ShouldIncludeBase64Padding()
    {
        // soundtouch-service's base64.URLEncoding decoder requires `=`
        // padding; stripping it makes the speaker enter INVALID_SOURCE.
        var station = new RadioBrowserStation
        {
            // Length 1 ⇒ base64 has two trailing `=` ("a" → "YQ==")
            Url = "a",
        };

        var encoded = station.PlaybackLocation
            .Replace("http://localhost:8000/custom/v1/playback/", "")
            .Split('?')[0];
        Assert.EndsWith("==", encoded);
    }
}
