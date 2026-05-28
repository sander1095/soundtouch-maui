using SoundTouchMaui.Pages;

namespace SoundTouchMaui;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute("main", typeof(MainPage));
        Routing.RegisterRoute("setup", typeof(SetupPage));
        Routing.RegisterRoute("browse", typeof(BrowsePage));
        Routing.RegisterRoute("about", typeof(AboutPage));
    }
}
