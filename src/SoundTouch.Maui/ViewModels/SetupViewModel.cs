using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Devices;
using SoundTouchMaui.Services;

namespace SoundTouchMaui.ViewModels;

public partial class SetupViewModel : ObservableObject
{
    private const string IosSimulatorFallbackHost = "192.168.178.31";
    private const int DefaultSpeakerPort = 8090;

    private readonly SoundTouchClient _client;
    private readonly DiscoveryService _discovery;
    private readonly ILogger<SetupViewModel> _logger;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    private string _host = SettingsService.Host;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    private string _port = SettingsService.Port?.ToString() ?? string.Empty;

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ManualToggleLabel))]
    private bool _showManualEntry;

    [ObservableProperty]
    private string _scanMessage = "Looking for SoundTouch speakers…";

    public ObservableCollection<DiscoveredDevice> DiscoveredDevices { get; } = new();

    public bool SupportsSimulatorManualFallback =>
        DeviceInfo.Current.Platform == DevicePlatform.iOS
        && DeviceInfo.Current.DeviceType == DeviceType.Virtual;

    public bool HasDiscoveredDevices => DiscoveredDevices.Count > 0;

    public bool ShowEmptyDiscoveryState => !IsScanning && !HasDiscoveredDevices;

    public string ManualToggleLabel => ShowManualEntry ? "Hide manual fields" : "Manual connect";

    public string ManualAssistMessage => SupportsSimulatorManualFallback
        ? $"iPhone Simulator often misses SoundTouch discovery. We prefilled {IosSimulatorFallbackHost}:{DefaultSpeakerPort} so you can connect directly."
        : "Discovery fills these in automatically when a speaker is found.";

    public string EmptyDiscoveryTitle => SupportsSimulatorManualFallback
        ? "Simulator discovery is limited"
        : "No speakers found yet";

    public string EmptyDiscoveryMessage => SupportsSimulatorManualFallback
        ? $"Use the manual fields above to connect directly to {IosSimulatorFallbackHost}:{DefaultSpeakerPort}."
        : "Tap Scan network again or use Manual connect if you already know the speaker IP.";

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

        DiscoveredDevices.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasDiscoveredDevices));
            OnPropertyChanged(nameof(ShowEmptyDiscoveryState));
        };

        if (SupportsSimulatorManualFallback && !SettingsService.HasSavedConnection)
        {
            ApplySimulatorFallbackFields();
            ScanMessage = $"iPhone Simulator may not find speakers automatically. Use {IosSimulatorFallbackHost}:{DefaultSpeakerPort} below.";
        }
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
                : SupportsSimulatorManualFallback
                    ? $"No speakers found in iPhone Simulator discovery. Use manual connect to {IosSimulatorFallbackHost}:{DefaultSpeakerPort}."
                    : "No speakers found on this network. Try Manual connect.";

            if (DiscoveredDevices.Count == 0 && SupportsSimulatorManualFallback)
            {
                ApplySimulatorFallbackFields();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "mDNS scan failed.");
            ScanMessage = SupportsSimulatorManualFallback
                ? $"Scan failed in iPhone Simulator. Use manual connect to {IosSimulatorFallbackHost}:{DefaultSpeakerPort}."
                : "Scan failed. Try Manual connect.";

            if (SupportsSimulatorManualFallback)
            {
                ApplySimulatorFallbackFields();
            }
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
    private void UseSimulatorFallback()
    {
        ApplySimulatorFallbackFields(force: true);
        Status = string.Empty;
        ScanMessage = $"Using manual iPhone Simulator fallback at {IosSimulatorFallbackHost}:{DefaultSpeakerPort}.";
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

    private void ApplySimulatorFallbackFields(bool force = false)
    {
        if (!SupportsSimulatorManualFallback)
            return;

        if (force || string.IsNullOrWhiteSpace(Host))
        {
            Host = IosSimulatorFallbackHost;
        }

        if (force || !int.TryParse(Port, out var parsedPort) || parsedPort != DefaultSpeakerPort)
        {
            Port = DefaultSpeakerPort.ToString();
        }

        ShowManualEntry = true;
    }
}
