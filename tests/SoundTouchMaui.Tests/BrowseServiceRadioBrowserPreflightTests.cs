using Microsoft.Extensions.Logging.Abstractions;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class BrowseServiceRadioBrowserPreflightTests
{
    [Fact]
    public void PreflightRadioBrowserPlayback_AllowsDirectStream()
    {
        var service = CreateBrowseService();

        var result = service.PreflightRadioBrowserPlayback(
            "https://stream.example.com/live.mp3",
            isHls: false);

        Assert.True(result.IsPlayable);
        Assert.Equal("allowed", result.Reason);
        Assert.Equal("https://stream.example.com/live.mp3", result.ResolvedUrl);
    }

    [Fact]
    public void PreflightRadioBrowserPlayback_BlocksWhenHlsFlagSet()
    {
        var service = CreateBrowseService();

        var result = service.PreflightRadioBrowserPlayback(
            "http://a.files.bbci.co.uk/media/live/manifesto/audio/simulcast/hls/nonuk/sbr_low/ak/bbc_afrique_radio.m3u8",
            isHls: true);

        Assert.False(result.IsPlayable);
        Assert.Equal("hls_not_supported", result.Reason);
        Assert.Contains("HLS", result.FailureMessage);
    }

    [Fact]
    public void PreflightRadioBrowserPlayback_BlocksM3u8ByExtension_EvenWithoutHlsFlag()
    {
        var service = CreateBrowseService();

        var result = service.PreflightRadioBrowserPlayback(
            "https://example.com/live.m3u8",
            isHls: false);

        Assert.False(result.IsPlayable);
        Assert.Equal("hls_not_supported", result.Reason);
        Assert.Equal("m3u8", result.PlaylistType);
    }

    [Fact]
    public void PreflightRadioBrowserPlayback_BlocksIndirectPlsPlaylist()
    {
        var service = CreateBrowseService();

        var result = service.PreflightRadioBrowserPlayback(
            "http://open.live.bbc.co.uk/example/station.pls",
            isHls: false);

        Assert.False(result.IsPlayable);
        Assert.Equal("indirect_playlist", result.Reason);
        Assert.Equal("pls", result.PlaylistType);
    }

    [Fact]
    public void PreflightRadioBrowserPlayback_BlocksEmptyUrl()
    {
        var service = CreateBrowseService();

        var result = service.PreflightRadioBrowserPlayback("", isHls: false);

        Assert.False(result.IsPlayable);
        Assert.Equal("no_stream_url", result.Reason);
    }

    [Fact]
    public void PreflightRadioBrowserPlayback_BlocksNonHttpUrl()
    {
        var service = CreateBrowseService();

        var result = service.PreflightRadioBrowserPlayback(
            "rtsp://example.com/live",
            isHls: false);

        Assert.False(result.IsPlayable);
        Assert.Equal("invalid_stream_url", result.Reason);
    }

    private static BrowseService CreateBrowseService()
    {
        var client = new HttpClient(new ThrowingHandler());
        return new BrowseService(new SingleClientFactory(client), NullLogger<BrowseService>.Instance);
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    // The RadioBrowser preflight is intentionally synchronous and metadata-only;
    // if a test ever causes a network call we want it to fail loudly.
    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("RadioBrowser preflight should not perform HTTP requests.");
    }
}
