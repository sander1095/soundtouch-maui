using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.ViewModels;

public partial class SetupViewModel : ObservableObject
{
    private readonly SoundTouchClient _client;
    private readonly ILogger<SetupViewModel> _logger;

    [ObservableProperty]
    private string _host = SettingsService.Host;

    [ObservableProperty]
    private string _port = SettingsService.Port.ToString();

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    public SetupViewModel(SoundTouchClient client, ILogger<SetupViewModel> logger)
    {
        _client = client;
        _logger = logger;
    }

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (IsBusy)
            return;

        Status = string.Empty;

        if (string.IsNullOrWhiteSpace(Host))
        {
            Status = "Host is required.";
            return;
        }

        if (!int.TryParse(Port, out var portNum) || portNum <= 0 || portNum > 65535)
        {
            Status = "Port must be a number 1-65535.";
            return;
        }

        IsBusy = true;
        try
        {
            _client.Configure(Host.Trim(), portNum);
            var info = await _client.GetInfoAsync();
            SettingsService.Host = Host.Trim();
            SettingsService.Port = portNum;
            SettingsService.IsConfigured = true;
            Status = $"Connected to {info.Name} ({info.Type})";
            await Shell.Current.GoToAsync("main");
        }
        catch (Exception ex)
        {
            Status = $"Failed to connect: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void UseDefaults()
    {
        Host = SettingsService.DefaultHost;
        Port = SettingsService.DefaultPort.ToString();
    }

    [RelayCommand]
    private void DismissStatus()
    {
        Status = string.Empty;
    }
}
