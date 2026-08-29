using Microsoft.Extensions.Time.Testing;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.Tests;

public sealed class HardwareVolumeControllerTests
{
    [Fact]
    public void TryHandle_WhenActive_SendsDirectionAndClaimsTheKey()
    {
        var sent = new List<HardwareVolumeDirection>();
        var controller = Create(sent, active: true);

        var handled = controller.TryHandle(HardwareVolumeDirection.Up);

        Assert.True(handled);
        Assert.Equal(new[] { HardwareVolumeDirection.Up }, sent);
    }

    [Fact]
    public void TryHandle_WhenActive_SendsVolumeDown()
    {
        var sent = new List<HardwareVolumeDirection>();
        var controller = Create(sent, active: true);

        controller.TryHandle(HardwareVolumeDirection.Down);

        Assert.Equal(new[] { HardwareVolumeDirection.Down }, sent);
    }

    [Fact]
    public void TryHandle_WhenNotActive_LeavesTheKeyToTheDevice()
    {
        // No saved connection, or the user is still on the setup page:
        // the hardware keys must keep changing the phone's own volume.
        var sent = new List<HardwareVolumeDirection>();
        var controller = Create(sent, active: false);

        var handled = controller.TryHandle(HardwareVolumeDirection.Up);

        Assert.False(handled);
        Assert.Empty(sent);
    }

    [Fact]
    public void TryHandle_RepeatWithinThrottleWindow_IsSwallowedNotSent()
    {
        // Android auto-repeats a held volume key ~20x/sec. Every repeat
        // must still be claimed (otherwise the system volume HUD pops
        // up mid-hold) but only ~8/sec may reach the speaker.
        var sent = new List<HardwareVolumeDirection>();
        var time = new FakeTimeProvider();
        var controller = Create(sent, active: true, time: time);

        controller.TryHandle(HardwareVolumeDirection.Up);
        time.Advance(TimeSpan.FromMilliseconds(50));
        var handled = controller.TryHandle(HardwareVolumeDirection.Up);

        Assert.True(handled);
        Assert.Single(sent);
    }

    [Fact]
    public void TryHandle_AfterThrottleWindow_SendsAgain()
    {
        var sent = new List<HardwareVolumeDirection>();
        var time = new FakeTimeProvider();
        var controller = Create(sent, active: true, time: time);

        controller.TryHandle(HardwareVolumeDirection.Up);
        time.Advance(TimeSpan.FromMilliseconds(200));
        controller.TryHandle(HardwareVolumeDirection.Up);

        Assert.Equal(2, sent.Count);
    }

    [Fact]
    public void TryHandle_ReversingDirection_SendsImmediately()
    {
        // Tapping down right after up is a deliberate correction, not a
        // repeat — throttling it would swallow the user's intent.
        var sent = new List<HardwareVolumeDirection>();
        var time = new FakeTimeProvider();
        var controller = Create(sent, active: true, time: time);

        controller.TryHandle(HardwareVolumeDirection.Up);
        time.Advance(TimeSpan.FromMilliseconds(20));
        controller.TryHandle(HardwareVolumeDirection.Down);

        Assert.Equal(new[] { HardwareVolumeDirection.Up, HardwareVolumeDirection.Down }, sent);
    }

    [Fact]
    public void TryHandle_WhenSendThrows_StillClaimsTheKey()
    {
        // A speaker that is off the network must not hand the keys back
        // to the device mid-session — that would jump the phone volume.
        var controller = new HardwareVolumeController(
            () => true,
            _ => throw new InvalidOperationException("speaker unreachable"),
            new FakeTimeProvider()
        );

        Assert.True(controller.TryHandle(HardwareVolumeDirection.Up));
    }

    [Fact]
    public void IsSpeakerControlActive_ReflectsTheGuardWithoutSending()
    {
        // The Android key-up handler needs to swallow the release of a
        // key it claimed on the way down, without sending a second step.
        var sent = new List<HardwareVolumeDirection>();
        var controller = Create(sent, active: true);

        Assert.True(controller.IsSpeakerControlActive);
        Assert.Empty(sent);
        Assert.False(Create(sent, active: false).IsSpeakerControlActive);
    }

    private static HardwareVolumeController Create(
        List<HardwareVolumeDirection> sent,
        bool active,
        TimeProvider? time = null
    ) =>
        new(
            () => active,
            direction =>
            {
                sent.Add(direction);
                return Task.CompletedTask;
            },
            time ?? new FakeTimeProvider()
        );
}
