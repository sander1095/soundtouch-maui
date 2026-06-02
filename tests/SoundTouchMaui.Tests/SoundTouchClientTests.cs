using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class SoundTouchClientTests
{
    [Fact]
    public async Task PowerAsync_ShouldSendPowerPressAndRelease()
    {
        var requests = new List<HttpRequestMessage>();
        var client = new SoundTouchClient(
            new TestHttpClientFactory(new HttpClient(new RecordingHandler(requests))),
            NullLogger<SoundTouchClient>.Instance
        );

        client.Configure("speaker.local", 8090);

        await client.PowerAsync();

        Assert.Collection(
            requests,
            press =>
            {
                Assert.Equal(HttpMethod.Post, press.Method);
                Assert.Equal("http://speaker.local:8090/key", press.RequestUri?.ToString());
                Assert.Equal(
                    "<key state=\"press\" sender=\"Gabbo\">POWER</key>",
                    press.Content!.ReadAsStringAsync().Result
                );
            },
            release =>
            {
                Assert.Equal(HttpMethod.Post, release.Method);
                Assert.Equal("http://speaker.local:8090/key", release.RequestUri?.ToString());
                Assert.Equal(
                    "<key state=\"release\" sender=\"Gabbo\">POWER</key>",
                    release.Content!.ReadAsStringAsync().Result
                );
            }
        );
    }

    private sealed class TestHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class RecordingHandler(List<HttpRequestMessage> requests) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var clone = new HttpRequestMessage(request.Method, request.RequestUri);

            if (request.Content is not null)
            {
                var body = await request.Content.ReadAsStringAsync(cancellationToken);
                clone.Content = new StringContent(body);

                foreach (var header in request.Content.Headers)
                {
                    clone.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            foreach (var header in request.Headers)
            {
                clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            requests.Add(clone);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(string.Empty),
            };
        }
    }
}
