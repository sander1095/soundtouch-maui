using Microsoft.Extensions.DependencyInjection;
using SoundTouchMaui.ViewModels;

namespace SoundTouchMaui;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;

        // Restore the user's persisted Light/Dark/System theme choice
        // before any pages are constructed so the first render uses it.
        UserAppTheme = Services.SettingsService.Theme;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var shell = new AppShell();
        var window = new Window(shell) { Title = "AfterTouch" };

        // Refresh the player when the OS hands the app back from
        // backgrounding — the speaker state may have changed while we
        // were away. Guarded so it only fires once we're actually
        // showing the player (not the setup screen).
        window.Resumed += (_, _) =>
        {
            if (!Services.SettingsService.HasSavedConnection)
                return;
            var vm = _services.GetService<MainViewModel>();
            if (vm is null)
                return;
            shell.Dispatcher.Dispatch(async () => await vm.RefreshAsync());
        };

#if MACCATALYST || WINDOWS
        // Desktop targets open at a width that triggers the two-column
        // adaptive layout (the MainPage breakpoint is 820px wide) and a
        // height tuned so every card on the player fits without scroll.
        // Users can shrink the window down to phone width afterwards;
        // the saved NSWindow frame is what controls subsequent launches.
        window.Width = 1180;
        window.Height = 640;
        window.MinimumWidth = 380;
        window.MinimumHeight = 560;
#endif

        // Push straight to the main player when the user already entered the
        // host/port; otherwise the setup page (root ShellContent) is shown.
        if (Services.SettingsService.HasSavedConnection)
        {
            shell.Dispatcher.DispatchDelayed(
                TimeSpan.FromMilliseconds(50),
                async () => await Shell.Current.GoToAsync("main")
            );
        }

        return window;
    }
}
