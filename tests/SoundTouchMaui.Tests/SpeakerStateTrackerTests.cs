using Microsoft.Extensions.Logging.Abstractions;
using SoundTouchMaui.Models;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class SpeakerStateTrackerTests
{
    [Fact]
    public void Record_PlayingSource_UpdatesLastKnownGood()
    {
        var tracker = CreateTracker();

        tracker.Record(
            new NowPlaying
            {
                Source = "TUNEIN",
                PlayStatus = "PLAY_STATE",
                ContentItem = new ContentItem { Source = "TUNEIN", ItemName = "Powerhitz" },
            }
        );

        Assert.NotNull(tracker.LastKnownGood);
        Assert.Equal("TUNEIN", tracker.LastKnownGood!.Source);
        Assert.False(tracker.IsInvalidSource);
    }

    [Fact]
    public void Record_BufferingState_DoesNotSnapshot()
    {
        // BUFFERING_STATE is the transient on the way to either
        // PLAY_STATE (good) or INVALID_SOURCE (bad). Snapshotting it
        // would make the Fix button loop right back into the failure.
        var tracker = CreateTracker();
        tracker.Record(
            new NowPlaying
            {
                Source = "STANDBY",
                ContentItem = new ContentItem { Source = "STANDBY" },
            }
        );

        tracker.Record(
            new NowPlaying
            {
                Source = "LOCAL_INTERNET_RADIO",
                PlayStatus = "BUFFERING_STATE",
                ContentItem = new ContentItem
                {
                    Source = "LOCAL_INTERNET_RADIO",
                    ItemName = "About to fail",
                    Location = "http://localhost:8000/custom/v1/playback/dead",
                },
            }
        );

        // Snapshot must still be STANDBY, NOT the doomed BUFFERING state.
        Assert.True(tracker.LastKnownGood!.IsStandby);
    }

    [Fact]
    public void Record_InvalidSource_DoesNotOverwriteLastKnownGood()
    {
        var tracker = CreateTracker();
        tracker.Record(
            new NowPlaying
            {
                Source = "LOCAL_INTERNET_RADIO",
                PlayStatus = "PLAY_STATE",
                ContentItem = new ContentItem { Source = "LOCAL_INTERNET_RADIO", ItemName = "NPO" },
            }
        );

        tracker.Record(new NowPlaying { Source = "INVALID_SOURCE" });

        Assert.Equal("LOCAL_INTERNET_RADIO", tracker.LastKnownGood!.Source);
        Assert.Equal("NPO", tracker.LastKnownGood.ContentItem!.ItemName);
        Assert.True(tracker.IsInvalidSource);
    }

    [Fact]
    public void Record_StandbyCountsAsGood_SoFixCanRestoreToStandby()
    {
        // STANDBY is a valid resting state. If the user paused and the
        // speaker later got stuck, Fix should restore to STANDBY (via POWER).
        var tracker = CreateTracker();

        tracker.Record(
            new NowPlaying
            {
                Source = "STANDBY",
                ContentItem = new ContentItem { Source = "STANDBY" },
            }
        );

        Assert.NotNull(tracker.LastKnownGood);
        Assert.True(tracker.LastKnownGood!.IsStandby);
    }

    [Fact]
    public void Record_EmptySource_IsIgnored()
    {
        var tracker = CreateTracker();

        tracker.Record(new NowPlaying { Source = string.Empty });

        Assert.Null(tracker.LastKnownGood);
    }

    [Fact]
    public void InvalidSourceChanged_FiresOnceOnTransitions()
    {
        var tracker = CreateTracker();
        var events = new List<bool>();
        tracker.InvalidSourceChanged += events.Add;

        tracker.Record(new NowPlaying { Source = "TUNEIN", PlayStatus = "PLAY_STATE" }); // good → good, no event
        tracker.Record(new NowPlaying { Source = "INVALID_SOURCE" }); // good → bad, event(true)
        tracker.Record(new NowPlaying { Source = "INVALID_SOURCE" }); // bad → bad, no event
        tracker.Record(
            new NowPlaying { Source = "LOCAL_INTERNET_RADIO", PlayStatus = "PLAY_STATE" }
        ); // bad → good, event(false)

        Assert.Equal([true, false], events);
    }

    private static SpeakerStateTracker CreateTracker()
    {
        var ws = new SoundTouchWebSocket(NullLogger<SoundTouchWebSocket>.Instance);
        return new SpeakerStateTracker(ws, NullLogger<SpeakerStateTracker>.Instance);
    }
}
