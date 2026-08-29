namespace SoundTouchMaui.Services;

public enum HardwareVolumeDirection
{
    Up,
    Down,
}

/// <summary>
/// Decides what a hardware volume key press should do: drive the
/// speaker, or fall through to the device's own volume. Deliberately
/// free of MAUI types so the unit test project (plain net10.0) can
/// link it in — the platform-specific bits are supplied as delegates
/// from <c>MauiProgram</c>.
/// </summary>
public sealed class HardwareVolumeController
{
    // Android auto-repeats a held volume key roughly 20x per second.
    // Forwarding every repeat would fire ~20 HTTP calls/sec at the
    // speaker; one step per 120ms still feels instant while holding.
    private static readonly TimeSpan MinSendInterval = TimeSpan.FromMilliseconds(120);

    private readonly Func<bool> _isSpeakerControlActive;
    private readonly Func<HardwareVolumeDirection, Task> _send;
    private readonly TimeProvider _time;

    private DateTimeOffset _lastSentAt = DateTimeOffset.MinValue;
    private HardwareVolumeDirection? _lastSentDirection;

    public HardwareVolumeController(
        Func<bool> isSpeakerControlActive,
        Func<HardwareVolumeDirection, Task> send,
        TimeProvider? time = null
    )
    {
        _isSpeakerControlActive = isSpeakerControlActive;
        _send = send;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>
    /// Whether the speaker currently owns the hardware volume keys.
    /// Lets a platform swallow the key-up of a press it already claimed
    /// without sending another step.
    /// </summary>
    public bool IsSpeakerControlActive => _isSpeakerControlActive();

    /// <summary>
    /// Returns true when the press was claimed for the speaker and the
    /// platform must not pass it on. False means "not our key" — the
    /// device volume should change as usual.
    /// </summary>
    public bool TryHandle(HardwareVolumeDirection direction)
    {
        if (!_isSpeakerControlActive())
            return false;

        if (ShouldSend(direction))
        {
            _lastSentAt = _time.GetUtcNow();
            _lastSentDirection = direction;
            FireAndForget(direction);
        }

        // Throttled repeats are still swallowed: handing them back mid
        // hold would pop up the system volume HUD over the app.
        return true;
    }

    private bool ShouldSend(HardwareVolumeDirection direction)
    {
        // A reversal is a deliberate correction, not an auto-repeat, so
        // it never waits for the throttle window.
        if (_lastSentDirection != direction)
            return true;

        return _time.GetUtcNow() - _lastSentAt >= MinSendInterval;
    }

    private void FireAndForget(HardwareVolumeDirection direction)
    {
        // The key handler must return synchronously, and a speaker that
        // has dropped off the network must not throw into the platform's
        // key dispatch. The view model surfaces failures itself.
        _ = SendAsync(direction);
    }

    private async Task SendAsync(HardwareVolumeDirection direction)
    {
        try
        {
            await _send(direction);
        }
        catch
        {
            // Ignored — see FireAndForget.
        }
    }
}
