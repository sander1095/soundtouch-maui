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
