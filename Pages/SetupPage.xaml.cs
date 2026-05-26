using SoundTouchMaui.ViewModels;

namespace SoundTouchMaui.Pages;

public partial class SetupPage : ContentPage
{
    public SetupPage(SetupViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
