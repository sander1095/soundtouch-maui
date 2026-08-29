using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Microsoft.Extensions.DependencyInjection;
using SoundTouchMaui.Services;

namespace SoundTouchMaui;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize
        | ConfigChanges.Orientation
        | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.Density
)]
public class MainActivity : MauiAppCompatActivity
{
    private HardwareVolumeController? _volumeKeys;

    // Resolved on first press rather than in OnCreate: the DI container
    // is only guaranteed to be up once the app has started.
    private HardwareVolumeController? VolumeKeys =>
        _volumeKeys ??=
            IPlatformApplication.Current?.Services.GetService<HardwareVolumeController>();

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (ToDirection(keyCode) is { } direction && VolumeKeys?.TryHandle(direction) == true)
            return true;

        return base.OnKeyDown(keyCode, e);
    }

    public override bool OnKeyUp(Keycode keyCode, KeyEvent? e)
    {
        // Swallow the release of a key we claimed on the way down —
        // otherwise Android still flashes its own volume HUD over the app.
        if (ToDirection(keyCode) is not null && VolumeKeys?.IsSpeakerControlActive == true)
            return true;

        return base.OnKeyUp(keyCode, e);
    }

    private static HardwareVolumeDirection? ToDirection(Keycode keyCode) =>
        keyCode switch
        {
            Keycode.VolumeUp => HardwareVolumeDirection.Up,
            Keycode.VolumeDown => HardwareVolumeDirection.Down,
            _ => null,
        };
}
