using SoundTouchMaui.ViewModels;

namespace SoundTouchMaui.Pages;

public partial class MainPage : ContentPage
{
    private readonly MainViewModel _vm;

    public MainPage(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Services.SettingsService.HasSavedConnection)
        {
            await _vm.RefreshAsync();
        }
    }

    private async void OnVolumeDragCompleted(object? sender, EventArgs e)
    {
        if (sender is Slider slider)
        {
            await _vm.SetVolumeAsync((int)Math.Round(slider.Value));
        }
    }

    private async void OnBassDragCompleted(object? sender, EventArgs e)
    {
        if (sender is Slider slider)
        {
            await _vm.SetBassAsync((int)Math.Round(slider.Value));
        }
    }
}
