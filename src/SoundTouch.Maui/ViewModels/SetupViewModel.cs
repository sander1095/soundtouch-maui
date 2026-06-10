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
    public partial string Host { get; set; } = SettingsService.Host;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    public partial string Port { get; set; } = SettingsService.Port?.ToString() ?? string.Empty;

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ManualToggleLabel))]
    public partial bool ShowManualEntry { get; set; }

    [ObservableProperty]
    public partial string ScanMessage { get; set; } = "Looking for SoundTouch speakers…";

    public ObservableCollection<DiscoveredDevice> DiscoveredDevices { get; } = new();

    public bool HasDiscoveredDevices => DiscoveredDevices.Count > 0;

    public bool ShowEmptyDiscoveryState => !IsScanning && !HasDiscoveredDevices;

    public string ManualToggleLabel => ShowManualEntry ? "Hide manual fields" : "Manual connect";
    public string EmptyDiscoveryTitle => "No speakers found yet";
    public string EmptyDiscoveryMessage =>
        "Tap Scan network again or use Manual connect if you already know the speaker IP.";

    public bool CanConnect =>
        !IsBusy
        && !string.IsNullOrWhiteSpace(Host)
        && int.TryParse(Port, out var p)
        && p > 0
        && p <= 65535;

    public SetupViewModel(
        SoundTouchClient client,
        DiscoveryService discovery,
        ILogger<SetupViewModel> logger
    )
    {
        _client = client;
        _discovery = discovery;
        _logger = logger;

        DiscoveredDevices.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasDiscoveredDevices));
            OnPropertyChanged(nameof(ShowEmptyDiscoveryState));
        };
    }

    [RelayCommand]
    public async Task ScanAsync()
    {
        if (IsScanning)
            return;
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
            ScanMessage =
                DiscoveredDevices.Count > 0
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
        if (device is null)
            return;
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
            var trimmedHost = Host.Trim();
            _client.Configure(trimmedHost, portNum);
            await _client.GetInfoAsync();
            SettingsService.Host = trimmedHost;
            SettingsService.Port = portNum;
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
    private void DismissStatus()
    {
        Status = string.Empty;
    }

    partial void OnIsScanningChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyDiscoveryState));
    }
}
