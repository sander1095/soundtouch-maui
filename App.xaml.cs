namespace SoundTouchMaui;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var shell = new AppShell();
        var window = new Window(shell)
        {
            Title = "AfterTouch",
        };

#if MACCATALYST || WINDOWS
        // Give desktop targets a phone-shaped default window — the layout
        // is designed for portrait so a tall narrow window looks better
        // than the system default.
        window.Width = 520;
        window.Height = 900;
        window.MinimumWidth = 380;
        window.MinimumHeight = 640;
#endif

        // Push straight to the main player when the user already entered the
        // host/port; otherwise the setup page (root ShellContent) is shown.
        if (Services.SettingsService.IsConfigured)
        {
            shell.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(50),
                async () => await Shell.Current.GoToAsync("main"));
        }

        return window;
    }
}
