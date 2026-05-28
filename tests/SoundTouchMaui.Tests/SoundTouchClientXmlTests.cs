using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class SoundTouchClientXmlTests
{
    [Fact]
    public async Task SelectContentItemAsync_ShouldEmitEmptySourceAccountAttribute()
    {
        var handler = new CaptureHandler();
        var httpClient = new HttpClient(handler);
        var client = new SoundTouchClient(new SingleClientFactory(httpClient), NullLogger<SoundTouchClient>.Instance);
        client.Configure("192.0.2.10", 8090);

        await client.SelectContentItemAsync(
            source: "LOCAL_INTERNET_RADIO",
            type: "stationurl",
            location: "https://all.api.radio-browser.info/soundtouch/stations/byuuid/123-456",
            itemName: "Test Station",
            containerArt: "https://example.com/art.png",
            isPresetable: true);

        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal("http://192.0.2.10:8090/select", handler.LastRequest.RequestUri!.ToString());
        Assert.Contains("source=\"LOCAL_INTERNET_RADIO\"", handler.LastBody);
        Assert.Contains("sourceAccount=\"\"", handler.LastBody);
        Assert.Contains("location=\"https://all.api.radio-browser.info/soundtouch/stations/byuuid/123-456\"", handler.LastBody);
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(string.Empty),
            };
        }
    }
}
