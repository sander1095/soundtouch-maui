using CommunityToolkit.Mvvm.ComponentModel;

namespace SoundTouchMaui.Services;

/// <summary>
/// Shared state behind the on-screen volume bar. The hardware volume
/// keys work on every page, but only the player page has volume UI of
/// its own — this drives a small HUD so a press is visible everywhere.
/// MAUI-free (the dispatcher comes in as a delegate) so it can be unit
/// tested; see <see cref="HardwareVolumeController"/> for the same shape.
/// </summary>
public partial class VolumeHudState : ObservableObject
{
    /// <summary>Height of the bar in device-independent pixels. The
    /// view binds to this so the fill maths lives in one place.</summary>
    public const double TrackHeight = 160;

    /// <summary>How long the bar lingers after the last press.</summary>
    public static readonly TimeSpan VisibleFor = TimeSpan.FromMilliseconds(1200);

    private readonly ITimer _hideTimer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FillHeight))]
    public partial int Level { get; set; }

    [ObservableProperty]
    public partial bool IsVisible { get; set; }

    public double FillHeight => Math.Clamp(Level, 0, 100) / 100d * TrackHeight;

    public VolumeHudState(TimeProvider? time = null, Action<Action>? dispatch = null)
    {
        var dispatchToUi = dispatch ?? (action => action());

        _hideTimer = (time ?? TimeProvider.System).CreateTimer(
            _ => dispatchToUi(() => IsVisible = false),
            state: null,
            dueTime: Timeout.InfiniteTimeSpan,
            period: Timeout.InfiniteTimeSpan
        );
    }

    /// <summary>
    /// Shows the bar at <paramref name="level"/> and restarts the dwell
    /// time, so a held key keeps it up rather than blinking it.
    /// </summary>
    public void Show(int level)
    {
        Level = level;
        IsVisible = true;
        _hideTimer.Change(VisibleFor, Timeout.InfiniteTimeSpan);
    }
}
