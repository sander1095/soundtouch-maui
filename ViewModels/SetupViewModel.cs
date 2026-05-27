using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.ViewModels;

public partial class SetupViewModel : ObservableObject
{
    private readonly SoundTouchClient _client;
    private readonly DiscoveryService _discovery;
    private readonly ILogger<SetupViewModel> _logger;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    private string _host = SettingsService.Host;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    private string _port = SettingsService.Port.ToString();

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _showManualEntry;

    [ObservableProperty]
    private string _scanMessage = "Looking for SoundTouch speakers…";

    public ObservableCollection<DiscoveredDevice> DiscoveredDevices { get; } = new();

    public bool CanConnect =>
        !IsBusy
        && !string.IsNullOrWhiteSpace(Host)
        && int.TryParse(Port, out var p)
        && p > 0
        && p <= 65535;

    public SetupViewModel(SoundTouchClient client, DiscoveryService discovery, ILogger<SetupViewModel> logger)
    {
        _client = client;
        _discovery = discovery;
        _logger = logger;
    }

    [RelayCommand]
    public async Task ScanAsync()
    {
        if (IsScanning) return;
        IsScanning = true;
        DiscoveredDevices.Clear();
        ScanMessage = "Looking for SoundTouch speakers…";
        try
        {
            var devices = await _discovery.ScanAsync();
            foreach (var d in devices)
            {
                DiscoveredDevices.Add(d);
            }
            ScanMessage = DiscoveredDevices.Count > 0
                ? $"Found {DiscoveredDevices.Count} speaker{(DiscoveredDevices.Count == 1 ? "" : "s")}."
                : "No speakers found on this network. Try Manual connect.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "mDNS scan failed.");
            ScanMessage = "Scan failed. Try Manual connect.";
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    public async Task SelectDeviceAsync(DiscoveredDevice? device)
    {
        if (device is null) return;
        Host = device.Host;
        Port = device.Port.ToString();
        await ConnectAsync();
    }

    [RelayCommand]
    private void ToggleManual()
    {
        ShowManualEntry = !ShowManualEntry;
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
