using System.Diagnostics;

namespace SoundTouchMaui.Telemetry;

public static class ClientTelemetry
{
    public const string ActivitySourceName = "SoundTouchMaui.Client";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    public static Activity? StartSpeakerAction(
        string activityName,
        string? speakerBaseUrl,
        Action<Activity>? enrich = null
    )
    {
        var activity = ActivitySource.StartActivity(activityName, ActivityKind.Internal);
        if (activity is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(speakerBaseUrl))
        {
            activity.SetTag("soundtouch.speaker.base_url", speakerBaseUrl);

            if (Uri.TryCreate(speakerBaseUrl, UriKind.Absolute, out var speakerUri))
            {
                activity.SetTag("server.address", speakerUri.Host);
                activity.SetTag("server.port", speakerUri.Port);
            }
        }

        enrich?.Invoke(activity);
        return activity;
    }

    public static void RecordSuccess(Activity? activity)
    {
        activity?.SetStatus(ActivityStatusCode.Ok);
    }

    public static void RecordFailure(Activity? activity, Exception exception)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetStatus(ActivityStatusCode.Error, exception.Message);
        activity.AddEvent(
            new ActivityEvent(
                "exception",
                tags: new ActivityTagsCollection
                {
                    ["exception.type"] = exception.GetType().FullName,
                    ["exception.message"] = exception.Message,
                }
            )
        );
    }
}
