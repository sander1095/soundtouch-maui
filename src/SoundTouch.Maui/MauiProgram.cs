using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.DevFlow.Agent;
using SoundTouchMaui.Pages;
using SoundTouchMaui.Services;
using SoundTouchMaui.ViewModels;

namespace SoundTouchMaui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.AddServiceDefaults();

        // Centralised HttpClient configuration. The speaker on the LAN is
        // typically faster than the WAN call out to radio-browser.info, so
        // the two clients get different timeouts.
        builder.Services.AddHttpClient(
            SoundTouchClient.HttpClientName,
            c =>
            {
                c.Timeout = TimeSpan.FromSeconds(10);
            }
        );
        builder.Services.AddHttpClient(
            BrowseService.HttpClientName,
            c =>
            {
                c.Timeout = TimeSpan.FromSeconds(15);
            }
        );

        builder.Services.AddSingleton<SoundTouchClient>();
        builder.Services.AddSingleton<SoundTouchWebSocket>();
        builder.Services.AddSingleton<BrowseService>();
        builder.Services.AddSingleton<DiscoveryService>();
        builder.Services.AddSingleton<SpeakerStateTracker>();
        builder.Services.AddSingleton<SpeakerRecovery>();
        builder.Services.AddSingleton<IDialogService, DialogService>();

        // Hardware volume keys (Android). The controller itself is
        // MAUI-free; the two platform-aware decisions live here:
        // whether the speaker owns the keys right now, and how a step
        // is sent. The view model is resolved lazily so the first key
        // press doesn't force it into existence before the player page.
        builder.Services.AddSingleton(_ => new VolumeHudState(dispatch: action =>
            MainThread.BeginInvokeOnMainThread(action)
        ));

        builder.Services.AddSingleton(sp => new HardwareVolumeController(
            isSpeakerControlActive: () =>
                SettingsService.HasSavedConnection
                && Shell.Current?.CurrentPage is { } current
                && current is not SetupPage,
            send: direction =>
            {
                var vm = sp.GetRequiredService<MainViewModel>();
                var pending =
                    direction == HardwareVolumeDirection.Up
                        ? vm.VolumeUpCommand.ExecuteAsync(null)
                        : vm.VolumeDownCommand.ExecuteAsync(null);

                // The command bumps VolumeLevel synchronously before its
                // first await, so this reads the value the user is about
                // to hear rather than the previous one.
                sp.GetRequiredService<VolumeHudState>().Show(vm.VolumeLevel);
                return pending;
            }
        ));

        builder.Services.AddSingleton<SetupViewModel>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<BrowseViewModel>();
        builder.Services.AddSingleton<AboutViewModel>();

        builder.Services.AddSingleton<SetupPage>();
        builder.Services.AddSingleton<MainPage>();
        builder.Services.AddSingleton<BrowsePage>();
        builder.Services.AddSingleton<AboutPage>();

#if DEBUG
        builder.AddMauiDevFlowAgent();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
