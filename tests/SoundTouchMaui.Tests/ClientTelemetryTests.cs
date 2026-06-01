using System.Diagnostics;
using SoundTouchMaui.Telemetry;

namespace SoundTouchMaui.Tests;

public sealed class ClientTelemetryTests
{
    [Fact]
    public void StartSpeakerAction_ShouldPopulateLowCardinalitySpeakerTags()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ClientTelemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
        };

        ActivitySource.AddActivityListener(listener);

        using var activity = ClientTelemetry.StartSpeakerAction(
            "soundtouch.volume.set",
            "http://living-room.local:8090",
            currentActivity => currentActivity.SetTag("soundtouch.volume.level", 42)
        );

        Assert.NotNull(activity);
        Assert.Equal("soundtouch.volume.set", activity.DisplayName);
        Assert.Equal(ActivityKind.Internal, activity.Kind);
        Assert.Equal(
            "http://living-room.local:8090",
            activity.GetTagItem("soundtouch.speaker.base_url")
        );
        Assert.Equal("living-room.local", activity.GetTagItem("server.address"));
        Assert.Equal(8090, activity.GetTagItem("server.port"));
        Assert.Equal(42, activity.GetTagItem("soundtouch.volume.level"));
    }

    [Fact]
    public void RecordFailure_ShouldMarkActivityAsError()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ClientTelemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
        };

        ActivitySource.AddActivityListener(listener);

        using var activity = ClientTelemetry.StartSpeakerAction(
            "soundtouch.preset.select",
            "http://living-room.local:8090"
        );
        var exception = new InvalidOperationException("boom");

        ClientTelemetry.RecordFailure(activity, exception);

        Assert.NotNull(activity);
        Assert.Equal(ActivityStatusCode.Error, activity.Status);
        Assert.Equal("boom", activity.StatusDescription);
    }
}
