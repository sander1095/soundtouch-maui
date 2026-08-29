using Microsoft.Extensions.Time.Testing;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class VolumeHudStateTests
{
    [Fact]
    public void Show_MakesTheHudVisibleAtTheGivenLevel()
    {
        var hud = new VolumeHudState(new FakeTimeProvider());

        hud.Show(42);

        Assert.True(hud.IsVisible);
        Assert.Equal(42, hud.Level);
    }

    [Fact]
    public void Show_HidesItselfOnceTheDwellTimeHasPassed()
    {
        var time = new FakeTimeProvider();
        var hud = new VolumeHudState(time);

        hud.Show(42);
        time.Advance(VolumeHudState.VisibleFor);

        Assert.False(hud.IsVisible);
    }

    [Fact]
    public void Show_StaysVisibleWhileTheDwellTimeIsStillRunning()
    {
        var time = new FakeTimeProvider();
        var hud = new VolumeHudState(time);

        hud.Show(42);
        time.Advance(VolumeHudState.VisibleFor - TimeSpan.FromMilliseconds(1));

        Assert.True(hud.IsVisible);
    }

    [Fact]
    public void Show_Again_RestartsTheDwellTimeInsteadOfHidingOnTheFirstDeadline()
    {
        // Holding the volume key sends a step every 120ms; the bar must
        // stay up for the whole hold, not blink out mid-way.
        var time = new FakeTimeProvider();
        var hud = new VolumeHudState(time);

        hud.Show(42);
        time.Advance(TimeSpan.FromMilliseconds(1000));
        hud.Show(43);
        time.Advance(TimeSpan.FromMilliseconds(1000));

        Assert.True(hud.IsVisible);
        Assert.Equal(43, hud.Level);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, VolumeHudState.TrackHeight / 2)]
    [InlineData(100, VolumeHudState.TrackHeight)]
    public void FillHeight_IsProportionalToTheLevel(int level, double expected)
    {
        var hud = new VolumeHudState(new FakeTimeProvider());

        hud.Show(level);

        Assert.Equal(expected, hud.FillHeight);
    }

    [Fact]
    public void FillHeight_RaisesPropertyChanged_SoTheBarRedraws()
    {
        var hud = new VolumeHudState(new FakeTimeProvider());
        var changed = new List<string?>();
        hud.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        hud.Show(30);

        Assert.Contains(nameof(VolumeHudState.FillHeight), changed);
    }

    [Fact]
    public void Hiding_IsHandedToTheDispatcher_NotTheTimerThread()
    {
        // The timer fires on a pool thread; touching a bound property
        // off the UI thread is a crash on Android.
        var time = new FakeTimeProvider();
        var dispatched = 0;
        var hud = new VolumeHudState(
            time,
            action =>
            {
                dispatched++;
                action();
            }
        );

        hud.Show(42);
        time.Advance(VolumeHudState.VisibleFor);

        Assert.Equal(1, dispatched);
        Assert.False(hud.IsVisible);
    }
}
