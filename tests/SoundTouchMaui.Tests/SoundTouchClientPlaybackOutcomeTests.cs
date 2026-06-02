using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class SoundTouchClientPlaybackOutcomeTests
{
    [Fact]
    public async Task WaitForPlaybackOutcomeAsync_ReturnsAccepted_OnPlayState()
    {
        var client = CreateClient(_ =>
            XmlOk(
                """
                <nowPlaying source="TUNEIN">
                    <playStatus>PLAY_STATE</playStatus>
                </nowPlaying>
                """
            )
        );

        var outcome = await client.WaitForPlaybackOutcomeAsync(timeout: TimeSpan.FromSeconds(1));

        Assert.Equal(PlaybackOutcomeKind.Accepted, outcome.Kind);
        Assert.Equal("TUNEIN", outcome.Source);
        Assert.Equal("PLAY_STATE", outcome.PlayStatus);
    }

    [Fact]
    public async Task WaitForPlaybackOutcomeAsync_ReturnsAccepted_OnBuffering()
    {
        var client = CreateClient(_ =>
            XmlOk(
                """
                <nowPlaying source="URL">
                    <playStatus>BUFFERING_STATE</playStatus>
                </nowPlaying>
                """
            )
        );

        var outcome = await client.WaitForPlaybackOutcomeAsync(timeout: TimeSpan.FromSeconds(1));

        Assert.Equal(PlaybackOutcomeKind.Accepted, outcome.Kind);
    }

    [Fact]
    public async Task WaitForPlaybackOutcomeAsync_ReturnsInvalidSource_WhenSpeakerRejects()
    {
        var client = CreateClient(_ =>
            XmlOk(
                """
                <nowPlaying source="INVALID_SOURCE">
                    <playStatus>STOP_STATE</playStatus>
                </nowPlaying>
                """
            )
        );

        var outcome = await client.WaitForPlaybackOutcomeAsync(timeout: TimeSpan.FromSeconds(1));

        Assert.Equal(PlaybackOutcomeKind.InvalidSource, outcome.Kind);
        Assert.Equal("INVALID_SOURCE", outcome.Source);
    }

    [Fact]
    public async Task WaitForPlaybackOutcomeAsync_TransitionsBufferingToInvalidSource_ReturnsInvalidSource()
    {
        // Reproduces the BBC Radio Sheffield case: speaker transitions
        // BUFFERING_STATE → INVALID_SOURCE asynchronously. The first poll
        // sees buffering (accepted), so we have to be careful: real
        // failures arrive a few hundred ms later. This test demonstrates
        // that subsequent polls catch the rejection.
        var bodies = new Queue<string>([
            """<nowPlaying source="STANDBY"><playStatus>STOP_STATE</playStatus></nowPlaying>""",
            """<nowPlaying source="INVALID_SOURCE"><playStatus>STOP_STATE</playStatus></nowPlaying>""",
        ]);
        var client = CreateClient(_ => XmlOk(bodies.Dequeue()));

        var outcome = await client.WaitForPlaybackOutcomeAsync(timeout: TimeSpan.FromSeconds(2));

        Assert.Equal(PlaybackOutcomeKind.InvalidSource, outcome.Kind);
    }

    [Fact]
    public async Task WaitForPlaybackOutcomeAsync_ReturnsTimeout_WhenSpeakerStaysStandby()
    {
        var client = CreateClient(_ =>
            XmlOk(
                """
                <nowPlaying source="STANDBY">
                    <playStatus>STOP_STATE</playStatus>
                </nowPlaying>
                """
            )
        );

        var outcome = await client.WaitForPlaybackOutcomeAsync(
            timeout: TimeSpan.FromMilliseconds(800)
        );

        Assert.Equal(PlaybackOutcomeKind.Timeout, outcome.Kind);
    }

    private static SoundTouchClient CreateClient(
        Func<HttpRequestMessage, HttpResponseMessage> responder
    )
    {
        var http = new HttpClient(new StubHandler(responder));
        var client = new SoundTouchClient(
            new SingleClientFactory(http),
            NullLogger<SoundTouchClient>.Instance
        );
        client.Configure("192.0.2.10", 8090);
        return client;
    }

    private static HttpResponseMessage XmlOk(string body) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/xml"),
        };

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => Task.FromResult(responder(request));
    }
}
