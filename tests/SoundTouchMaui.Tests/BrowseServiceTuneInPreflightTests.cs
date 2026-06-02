using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class BrowseServiceTuneInPreflightTests
{
    [Fact]
    public async Task PreflightTuneInPlaybackAsync_AllowsDirectStreams()
    {
        var handler = new StubHandler(_ =>
            JsonResponse(
                """
                {
                  "body": [
                    {
                      "url": "https://stream.example.com/live.mp3",
                      "is_direct": true,
                      "media_type": "mp3"
                    }
                  ]
                }
                """
            )
        );
        var service = CreateBrowseService(handler);

        var result = await service.PreflightTuneInPlaybackAsync("/v1/playback/station/s322692");

        Assert.True(result.IsPlayable);
        Assert.Equal("allowed", result.Reason);
        Assert.Equal("https://stream.example.com/live.mp3", result.ResolvedUrl);
        Assert.Single(handler.RequestUris);
        Assert.Contains("id=s322692", handler.RequestUris[0]);
    }

    [Fact]
    public async Task PreflightTuneInPlaybackAsync_BlocksIndirectPlaylistTargets()
    {
        var handler = new StubHandler(_ =>
            JsonResponse(
                """
                {
                  "body": [
                    {
                      "url": "http://open.live.bbc.co.uk/example/station.pls",
                      "is_direct": false,
                      "playlist_type": "pls",
                      "media_type": "mp3"
                    }
                  ]
                }
                """
            )
        );
        var service = CreateBrowseService(handler);

        var result = await service.PreflightTuneInPlaybackAsync("/v1/playback/station/s6854");

        Assert.False(result.IsPlayable);
        Assert.Equal("indirect_playlist", result.Reason);
        Assert.Contains("indirect playlist stream", result.FailureMessage);
        Assert.Equal("http://open.live.bbc.co.uk/example/station.pls", result.ResolvedUrl);
    }

    [Fact]
    public async Task PreflightTuneInPlaybackAsync_BlocksCompatibilityPlaceholder()
    {
        var handler = new StubHandler(_ =>
            JsonResponse(
                """
                {
                  "body": [
                    {
                      "url": "http://cdn-cms.tunein.com/service/Audio/notcompatible.enUS.mp3",
                      "is_direct": true,
                      "media_type": "mp3"
                    }
                  ]
                }
                """
            )
        );
        var service = CreateBrowseService(handler);

        var result = await service.PreflightTuneInPlaybackAsync("/v1/playback/station/s9999");

        Assert.False(result.IsPlayable);
        Assert.Equal("not_compatible", result.Reason);
        Assert.Contains("not compatible", result.FailureMessage);
    }

    private static BrowseService CreateBrowseService(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        return new BrowseService(
            new SingleClientFactory(client),
            NullLogger<BrowseService>.Instance
        );
    }

    private static HttpResponseMessage JsonResponse(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public List<string> RequestUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            RequestUris.Add(request.RequestUri!.ToString());
            return Task.FromResult(responder(request));
        }
    }
}
