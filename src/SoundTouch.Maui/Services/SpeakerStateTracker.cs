using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SoundTouchMaui.Models;
using SoundTouchMaui.Telemetry;

namespace SoundTouchMaui.Services;

// Session-singleton that remembers the most recent non-INVALID, non-empty
// /now_playing observation. The Fix button uses this to restore the speaker
// to exactly what it was doing before the speaker drifted into
// INVALID_SOURCE — far better UX than dropping the user to STANDBY.
//
// Two inputs feed the tracker:
//   1. The realtime WebSocket NowPlayingUpdated event (preferred — push).
//   2. Explicit Record() calls from view models when they call /now_playing
//      directly (e.g. MainViewModel's load path).
//
// Both routes flow through Observe() so the dedup + filter logic lives in
// one place.
public sealed class SpeakerStateTracker : IDisposable
{
    private readonly SoundTouchWebSocket _webSocket;
    private readonly ILogger<SpeakerStateTracker> _logger;
    private readonly object _gate = new();
    private NowPlaying? _lastKnownGood;
    private bool _isInvalidSource;

    public event Action<bool>? InvalidSourceChanged;

    public bool IsInvalidSource
    {
        get
        {
            lock (_gate)
                return _isInvalidSource;
        }
    }

    public NowPlaying? LastKnownGood
    {
        get
        {
            lock (_gate)
                return _lastKnownGood;
        }
    }

    public SpeakerStateTracker(SoundTouchWebSocket webSocket, ILogger<SpeakerStateTracker> logger)
    {
        _webSocket = webSocket;
        _logger = logger;
        _webSocket.NowPlayingUpdated += OnWebSocketNowPlayingUpdated;
    }

    public void Record(NowPlaying? snapshot) => Observe(snapshot);

    private void OnWebSocketNowPlayingUpdated(NowPlaying np) => Observe(np);

    private void Observe(NowPlaying? np)
    {
        if (np is null)
            return;

        var source = np.Source ?? string.Empty;
        var nowInvalid = string.Equals(
            source,
            "INVALID_SOURCE",
            StringComparison.OrdinalIgnoreCase
        );
        var wasInvalid = false;

        lock (_gate)
        {
            wasInvalid = _isInvalidSource;
            _isInvalidSource = nowInvalid;

            if (IsStableSnapshot(np))
            {
                _lastKnownGood = np;
            }
        }

        if (wasInvalid != nowInvalid)
        {
            _logger.LogInformation(
                "Speaker INVALID_SOURCE state changed: {WasInvalid} → {NowInvalid} (source={Source})",
                wasInvalid,
                nowInvalid,
                source
            );

            // Emit a short-lived activity so the transition shows up as a
            // single span in Aspire traces — easy to filter and correlate
            // with the /select call that caused it (or the Fix that
            // ended it).
            using var activity = ClientTelemetry.ActivitySource.StartActivity(
                "soundtouch.speaker.invalid_source_changed",
                ActivityKind.Internal
            );
            activity?.SetTag("soundtouch.invalid_source.now", nowInvalid);
            activity?.SetTag("soundtouch.invalid_source.prev", wasInvalid);
            activity?.SetTag("soundtouch.now_playing.source", source);
            activity?.SetTag("soundtouch.now_playing.play_status", np.PlayStatus ?? string.Empty);

            InvalidSourceChanged?.Invoke(nowInvalid);
        }
    }

    // Only snapshot states the speaker has settled on. BUFFERING_STATE is
    // a transient state on the way to either PLAY_STATE (good) or
    // INVALID_SOURCE (bad). Saving a BUFFERING snapshot would trick the
    // Fix button into re-selecting the same broken ContentItem and
    // looping right back into INVALID_SOURCE.
    private static bool IsStableSnapshot(NowPlaying np)
    {
        var source = np.Source ?? string.Empty;
        if (string.IsNullOrWhiteSpace(source))
            return false;
        if (string.Equals(source, "INVALID_SOURCE", StringComparison.OrdinalIgnoreCase))
            return false;

        // STANDBY is a valid resting state — accept it without a playStatus.
        if (string.Equals(source, "STANDBY", StringComparison.OrdinalIgnoreCase))
            return true;

        var status = np.PlayStatus ?? string.Empty;
        return string.Equals(status, "PLAY_STATE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "PAUSE_STATE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "STOP_STATE", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        _webSocket.NowPlayingUpdated -= OnWebSocketNowPlayingUpdated;
    }
}
