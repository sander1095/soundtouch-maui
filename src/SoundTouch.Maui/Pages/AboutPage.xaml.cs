using SoundTouchMaui.ViewModels;

namespace SoundTouchMaui.Pages;

public partial class AboutPage : ContentPage
{
    public AboutPage(AboutViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
