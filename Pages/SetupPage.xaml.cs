using SoundTouchMaui.ViewModels;

namespace SoundTouchMaui.Pages;

public partial class SetupPage : ContentPage
{
    private readonly SetupViewModel _vm;

    public SetupPage(SetupViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Kick off an initial mDNS scan when the user lands here.
        if (_vm.DiscoveredDevices.Count == 0 && !_vm.IsScanning)
        {
            await _vm.ScanAsync();
        }
    }
}
