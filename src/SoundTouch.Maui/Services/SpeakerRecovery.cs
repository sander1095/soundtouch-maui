using Microsoft.Extensions.Logging;
using SoundTouchMaui.Models;
using SoundTouchMaui.Telemetry;

namespace SoundTouchMaui.Services;

// What the Fix button actually does. The chain is built so the user keeps
// as much of their previous state as possible:
//
//   1. Restore the last-known-good /now_playing ContentItem (preferred).
//      If they were listening to NPO Radio 1 and the speaker just choked
//      on a new RadioBrowser pick, this puts them back on NPO Radio 1.
//      STANDBY snapshots restore via the POWER key (a /select STANDBY
//      content item gets UNKNOWN_SOURCE_ERROR while the speaker is stuck).
//   2. If we have no snapshot at all (cold start in INVALID_SOURCE),
//      press PRESET_1 — the speaker accepts hardware key presses while
//      stuck and most users have at least preset 1 configured.
//   3. Last resort, POWER → STANDBY. Always works, but loses state.
public sealed record SpeakerRecoveryOutcome(SpeakerRecoveryAction Action, string? Detail = null);

public enum SpeakerRecoveryAction
{
    RestoredSnapshot,
    UsedPreset1,
    ForcedStandby,
}

public sealed class SpeakerRecovery
{
    private readonly SoundTouchClient _client;
    private readonly SpeakerStateTracker _tracker;
    private readonly ILogger<SpeakerRecovery> _logger;

    public SpeakerRecovery(
        SoundTouchClient client,
        SpeakerStateTracker tracker,
        ILogger<SpeakerRecovery> logger
    )
    {
        _client = client;
        _tracker = tracker;
        _logger = logger;
    }

    public async Task<SpeakerRecoveryOutcome> RecoverAsync(CancellationToken ct = default)
    {
        using var activity = ClientTelemetry.StartSpeakerAction(
            "soundtouch.speaker.recover",
            _client.BaseUrl,
            enrich: a =>
            {
                var snap = _tracker.LastKnownGood;
                a.SetTag("soundtouch.recover.snapshot_present", snap is not null);
                a.SetTag("soundtouch.recover.snapshot_source", snap?.Source ?? "(none)");
                a.SetTag("soundtouch.recover.snapshot_play_status", snap?.PlayStatus ?? "(none)");
                a.SetTag(
                    "soundtouch.recover.snapshot_item_name",
                    snap?.ContentItem?.ItemName ?? "(none)"
                );
            }
        );

        try
        {
            var outcome = await RecoverCoreAsync(ct);
            activity?.SetTag("soundtouch.recover.action", outcome.Action.ToString());
            if (!string.IsNullOrWhiteSpace(outcome.Detail))
            {
                activity?.SetTag("soundtouch.recover.detail", outcome.Detail);
            }
            ClientTelemetry.RecordSuccess(activity);
            return outcome;
        }
        catch (Exception ex)
        {
            ClientTelemetry.RecordFailure(activity, ex);
            throw;
        }
    }

    private async Task<SpeakerRecoveryOutcome> RecoverCoreAsync(CancellationToken ct)
    {
        var snapshot = _tracker.LastKnownGood;

        // 1. STANDBY snapshot: just press POWER (/select STANDBY is rejected
        //    by a speaker stuck in INVALID_SOURCE, but the POWER key isn't).
        //    The speaker will end up exactly where the snapshot says: STANDBY.
        if (snapshot is not null && snapshot.IsStandby)
        {
            await _client.PowerAsync(ct);
            _logger.LogInformation("SpeakerRecovery: snapshot was STANDBY, sent POWER key.");
            return new SpeakerRecoveryOutcome(
                SpeakerRecoveryAction.RestoredSnapshot,
                "snapshot=STANDBY"
            );
        }

        // 2. Re-select the last good ContentItem.
        var item = snapshot?.ContentItem;
        if (
            item is not null
            && !string.IsNullOrWhiteSpace(item.Source)
            && !string.IsNullOrWhiteSpace(item.Location)
            && !string.Equals(item.Source, "INVALID_SOURCE", StringComparison.OrdinalIgnoreCase)
        )
        {
            try
            {
                await _client.SelectContentItemAsync(
                    source: item.Source,
                    type: item.Type,
                    location: item.Location,
                    itemName: item.ItemName,
                    sourceAccount: item.SourceAccount,
                    containerArt: item.ContainerArt,
                    isPresetable: item.IsPresetable,
                    ct: ct
                );
                _logger.LogInformation(
                    "SpeakerRecovery: restored snapshot {Source}/{ItemName}",
                    item.Source,
                    item.ItemName
                );
                return new SpeakerRecoveryOutcome(
                    SpeakerRecoveryAction.RestoredSnapshot,
                    $"{item.Source}/{item.ItemName}"
                );
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "SpeakerRecovery: snapshot restore failed, falling back.");
            }
        }

        // 3. No usable snapshot — press PRESET_1.
        try
        {
            await _client.SelectPresetAsync(1, ct);
            _logger.LogInformation("SpeakerRecovery: pressed PRESET_1.");
            return new SpeakerRecoveryOutcome(SpeakerRecoveryAction.UsedPreset1);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SpeakerRecovery: PRESET_1 failed, falling back to POWER.");
        }

        // 4. Last resort: POWER → STANDBY. Always works, but loses state.
        await _client.PowerAsync(ct);
        _logger.LogInformation("SpeakerRecovery: forced STANDBY via POWER.");
        return new SpeakerRecoveryOutcome(SpeakerRecoveryAction.ForcedStandby);
    }
}
