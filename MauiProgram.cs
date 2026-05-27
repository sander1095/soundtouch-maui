using Microsoft.Extensions.Logging;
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

        builder.Services.AddSingleton<SoundTouchClient>();
        builder.Services.AddSingleton<BrowseService>();
        builder.Services.AddSingleton<IDialogService, DialogService>();

        builder.Services.AddSingleton<SetupViewModel>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddTransient<BrowseViewModel>();

        builder.Services.AddSingleton<SetupPage>();
        builder.Services.AddSingleton<MainPage>();
        builder.Services.AddTransient<BrowsePage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
