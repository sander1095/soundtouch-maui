using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using SoundTouchMaui.Models;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class SpeakerRecoveryTests
{
    [Fact]
    public async Task Recover_WhenSnapshotIsValidContentItem_RestoresIt()
    {
        var handler = new CaptureHandler();
        var (client, tracker, recovery) = CreateRecovery(handler);

        tracker.Record(
            new NowPlaying
            {
                Source = "LOCAL_INTERNET_RADIO",
                PlayStatus = "PLAY_STATE",
                ContentItem = new ContentItem
                {
                    Source = "LOCAL_INTERNET_RADIO",
                    Type = "stationurl",
                    Location =
                        "http://localhost:8000/custom/v1/playback/aHR0cDovL2ljZWNhc3QvbnBv?name=NPO",
                    ItemName = "NPO Radio 1",
                    IsPresetable = true,
                },
            }
        );
        tracker.Record(new NowPlaying { Source = "INVALID_SOURCE" });

        var outcome = await recovery.RecoverAsync();

        Assert.Equal(SpeakerRecoveryAction.RestoredSnapshot, outcome.Action);
        Assert.Equal("/select", handler.LastPath);
        Assert.Contains("source=\"LOCAL_INTERNET_RADIO\"", handler.LastBody);
        Assert.Contains("NPO Radio 1", handler.LastBody);
        Assert.Contains("aHR0cDovL2ljZWNhc3QvbnBv", handler.LastBody);
    }

    [Fact]
    public async Task Recover_WhenSnapshotIsStandby_PressesPowerKey()
    {
        var handler = new CaptureHandler();
        var (_, tracker, recovery) = CreateRecovery(handler);

        tracker.Record(
            new NowPlaying
            {
                Source = "STANDBY",
                ContentItem = new ContentItem { Source = "STANDBY" },
            }
        );
        tracker.Record(new NowPlaying { Source = "INVALID_SOURCE" });

        var outcome = await recovery.RecoverAsync();

        Assert.Equal(SpeakerRecoveryAction.RestoredSnapshot, outcome.Action);
        // PowerAsync emits two /key POSTs (press + release).
        Assert.Equal("/key", handler.LastPath);
        Assert.Contains(">POWER<", handler.LastBody);
    }

    [Fact]
    public async Task Recover_WithoutSnapshot_PressesPreset1()
    {
        var handler = new CaptureHandler();
        var (_, _, recovery) = CreateRecovery(handler);

        var outcome = await recovery.RecoverAsync();

        Assert.Equal(SpeakerRecoveryAction.UsedPreset1, outcome.Action);
        Assert.Equal("/key", handler.LastPath);
        Assert.Contains(">PRESET_1<", handler.LastBody);
    }

    [Fact]
    public async Task Recover_WhenSnapshotIsInvalidSource_FallsBackToPreset1()
    {
        // Defensive: if the snapshot itself was INVALID_SOURCE (shouldn't
        // happen given the tracker filter, but verify the fallback works).
        var handler = new CaptureHandler();
        var (_, tracker, recovery) = CreateRecovery(handler);

        // Force a snapshot with INVALID_SOURCE by reflection-free path:
        // record a good snapshot, then a bad ContentItem manually.
        tracker.Record(
            new NowPlaying
            {
                Source = "TUNEIN",
                PlayStatus = "PLAY_STATE",
                ContentItem = new ContentItem { Source = "INVALID_SOURCE" },
            }
        );

        var outcome = await recovery.RecoverAsync();

        // Snapshot is a TUNEIN now_playing but the ContentItem.Source is
        // INVALID_SOURCE → recovery should refuse to restore and use the
        // preset fallback.
        Assert.Equal(SpeakerRecoveryAction.UsedPreset1, outcome.Action);
    }

    private static (
        SoundTouchClient client,
        SpeakerStateTracker tracker,
        SpeakerRecovery recovery
    ) CreateRecovery(CaptureHandler handler)
    {
        var http = new HttpClient(handler);
        var client = new SoundTouchClient(
            new SingleClientFactory(http),
            NullLogger<SoundTouchClient>.Instance
        );
        client.Configure("192.0.2.10", 8090);
        var ws = new SoundTouchWebSocket(NullLogger<SoundTouchWebSocket>.Instance);
        var tracker = new SpeakerStateTracker(ws, NullLogger<SpeakerStateTracker>.Instance);
        var recovery = new SpeakerRecovery(client, tracker, NullLogger<SpeakerRecovery>.Instance);
        return (client, tracker, recovery);
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public string LastPath { get; private set; } = string.Empty;
        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            LastPath = request.RequestUri!.AbsolutePath;
            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "<status>/select</status>",
                    Encoding.UTF8,
                    "application/xml"
                ),
            };
        }
    }
}
