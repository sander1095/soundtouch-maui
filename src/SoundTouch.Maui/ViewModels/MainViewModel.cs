using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using SoundTouchMaui.Models;
using SoundTouchMaui.Services;
using SoundTouchMaui.Telemetry;

namespace SoundTouchMaui.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly SoundTouchClient _client;
    private readonly SoundTouchWebSocket _webSocket;
    private readonly IDialogService _dialogs;
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty]
    private string _deviceName = "—";

    [ObservableProperty]
    private string _deviceType = string.Empty;

    [ObservableProperty]
    private string _baseUrl = string.Empty;

    [ObservableProperty]
    private string _source = string.Empty;

    [ObservableProperty]
    private string _track = string.Empty;

    [ObservableProperty]
    private string _artist = string.Empty;

    [ObservableProperty]
    private string _album = string.Empty;

    [ObservableProperty]
    private string _stationName = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _playStatus = string.Empty;

    [ObservableProperty]
    private string _artUrl = string.Empty;

    [ObservableProperty]
    private string _statusLabel = "Not connected";

    [ObservableProperty]
    private bool _isStandby = true;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private int _volumeLevel;


    [ObservableProperty]
    private int _bassLevel;

    [ObservableProperty]
    private int _bassMin = -9;

    [ObservableProperty]
    private int _bassMax = 0;

    [ObservableProperty]
    private bool _bassAvailable;

    [ObservableProperty]
    private bool _canSavePreset;

    [ObservableProperty]
    private bool _webSocketConnected;

    [ObservableProperty]
    private string _liveStatusLabel = "Live updates idle";

    // The ContentItem currently being reported by /now_playing. We hold
    // onto it so "Save as preset" can replay the same item into a slot.
    private ContentItem? _currentContentItem;

    // Timestamps of the last local slider edit. While a refresh is in
    // flight, we suppress overwriting Volume/Bass from the speaker for
    // ~1.2s so the knob doesn't jump back to the previous server value
    // while the user is still dragging.
    private DateTime _lastLocalVolumeEdit = DateTime.MinValue;
    private DateTime _lastLocalBassEdit = DateTime.MinValue;
    private static readonly TimeSpan LocalEditHoldOff = TimeSpan.FromMilliseconds(1200);

    public ObservableCollection<PresetViewItem> Presets { get; } = new();
    public ObservableCollection<RecentViewItem> Recents { get; } = new();

    private readonly SpeakerStateTracker _stateTracker;
    private readonly SpeakerRecovery _recovery;

    [ObservableProperty]
    private bool _invalidSourceDetected;

    public MainViewModel(SoundTouchClient client, SoundTouchWebSocket webSocket, IDialogService dialogs,
        SpeakerStateTracker stateTracker, SpeakerRecovery recovery, ILogger<MainViewModel> logger)
    {
        _client = client;
        _webSocket = webSocket;
        _dialogs = dialogs;
        _stateTracker = stateTracker;
        _recovery = recovery;
        _logger = logger;

        // Subscribe to real-time WebSocket push updates from the speaker.
        _webSocket.VolumeUpdated += OnWebSocketVolumeUpdated;
        _webSocket.NowPlayingUpdated += OnWebSocketNowPlayingUpdated;
        _webSocket.BassUpdated += OnWebSocketBassUpdated;
        _webSocket.PresetsUpdated += OnWebSocketPresetsUpdated;
        _webSocket.RecentsUpdated += OnWebSocketRecentsUpdated;
        _webSocket.ConnectionChanged += OnWebSocketConnectionChanged;

        _stateTracker.InvalidSourceChanged += OnInvalidSourceChanged;
        InvalidSourceDetected = _stateTracker.IsInvalidSource;
    }

    private void OnInvalidSourceChanged(bool isInvalid)
    {
        MainThread.BeginInvokeOnMainThread(() => InvalidSourceDetected = isInvalid);
    }

    [RelayCommand]
    private async Task FixSpeakerAsync()
    {
        using var activity = ClientTelemetry.ActivitySource.StartActivity(
            "soundtouch.ui.fix_button_pressed",
            ActivityKind.Internal);
        activity?.SetTag("soundtouch.ui.page", "main");

        try
        {
            var outcome = await _recovery.RecoverAsync();
            activity?.SetTag("soundtouch.recover.action", outcome.Action.ToString());
            _logger.LogInformation(
                "Fix speaker action completed: {Action} ({Detail})",
                outcome.Action,
                outcome.Detail ?? "(none)");
            StatusLabel = outcome.Action switch
            {
                SpeakerRecoveryAction.RestoredSnapshot => "Speaker restored.",
                SpeakerRecoveryAction.UsedPreset1 => "Speaker recovered via Preset 1.",
                SpeakerRecoveryAction.ForcedStandby => "Speaker turned off.",
                _ => "Recovery attempted.",
            };
        }
        catch (Exception ex)
        {
            ClientTelemetry.RecordFailure(activity, ex);
            _logger.LogWarning(ex, "Fix speaker action threw.");
            ErrorMessage = $"Fix failed: {ex.Message}";
        }
    }

    private void OnWebSocketConnectionChanged(bool connected)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            WebSocketConnected = connected;
            LiveStatusLabel = connected
                ? "Live updates connected"
                : "Reconnecting live updates...";
        });
    }

    private void OnWebSocketVolumeUpdated(Models.Volume vol)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Suppress overwrite if the user just moved the slider locally.
            if (DateTime.UtcNow - _lastLocalVolumeEdit > LocalEditHoldOff)
            {
                VolumeLevel = vol.ActualVolume;
            }
        });
    }

    private void OnWebSocketNowPlayingUpdated(Models.NowPlaying np)
    {
        MainThread.BeginInvokeOnMainThread(() => ApplyNowPlaying(np));
    }

    private void OnWebSocketBassUpdated(Models.Bass bass)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (DateTime.UtcNow - _lastLocalBassEdit > LocalEditHoldOff)
            {
                BassLevel = bass.ActualBass;
            }
        });
    }

    private void OnWebSocketPresetsUpdated()
    {
        // Reload presets from the HTTP API on a background thread.
        _ = MainThread.InvokeOnMainThreadAsync(() => LoadPresetsAsync());
    }

    private void OnWebSocketRecentsUpdated()
    {
        _ = MainThread.InvokeOnMainThreadAsync(() => LoadRecentsAsync());
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsBusy)
            return;

        if (string.IsNullOrEmpty(_client.BaseUrl))
        {
            if (!SettingsService.HasSavedConnection || SettingsService.Port is not int savedPort)
            {
                ErrorMessage = "Connect to a speaker first.";
                StatusLabel = "Not connected";
                return;
            }

            _client.Configure(SettingsService.Host, savedPort);
        }

        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            BaseUrl = _client.BaseUrl;

            var info = await _client.GetInfoAsync();
            DeviceName = string.IsNullOrWhiteSpace(info.Name) ? "(unnamed)" : info.Name;
            DeviceType = info.Type;

            var now = await _client.GetNowPlayingAsync();
            _stateTracker.Record(now);
            ApplyNowPlaying(now);

            var vol = await _client.GetVolumeAsync();
            if (DateTime.UtcNow - _lastLocalVolumeEdit > LocalEditHoldOff)
            {
                VolumeLevel = vol.ActualVolume;
            }


            try
            {
                var caps = await _client.GetBassCapabilitiesAsync();
                BassAvailable = caps.BassAvailable;
                BassMin = caps.BassMin;
                BassMax = caps.BassMax;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Bass capabilities probe failed; hiding bass control.");
                BassAvailable = false;
            }

            if (BassAvailable)
            {
                try
                {
                    var bass = await _client.GetBassAsync();
                    if (DateTime.UtcNow - _lastLocalBassEdit > LocalEditHoldOff)
                    {
                        BassLevel = bass.ActualBass;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Bass level read failed; hiding bass control.");
                    BassAvailable = false;
                }
            }

            await LoadPresetsAsync();
            await LoadRecentsAsync();

            if (!string.IsNullOrWhiteSpace(SettingsService.Host))
            {
                if (!_webSocket.IsConnected || !string.Equals(_webSocket.Host, SettingsService.Host, StringComparison.OrdinalIgnoreCase))
                {
                    LiveStatusLabel = "Connecting live updates...";
                }

                // Start WebSocket for real-time push updates (non-blocking).
                _ = EnsureWebSocketConnectedAsync();
            }

            StatusLabel = $"Updated {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error: {ex.Message}";
            StatusLabel = "Connection failed";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task EnsureWebSocketConnectedAsync()
    {
        var host = SettingsService.Host;
        if (string.IsNullOrWhiteSpace(host))
            return;

        if (_webSocket.IsConnected && string.Equals(_webSocket.Host, host, StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            await _webSocket.ConnectAsync(host);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WebSocket connection failed; real-time updates unavailable.");
            await MainThread.InvokeOnMainThreadAsync(() => LiveStatusLabel = "Live updates unavailable");
        }
    }

    private void ApplyNowPlaying(NowPlaying now)
    {
        Source = now.Source ?? string.Empty;
        IsStandby = now.IsStandby;
        Track = now.Track ?? string.Empty;
        Artist = now.Artist ?? string.Empty;
        Album = now.Album ?? string.Empty;
        StationName = now.StationName ?? string.Empty;
        Description = now.Description ?? string.Empty;
        PlayStatus = now.PlayStatus ?? string.Empty;
        ArtUrl = ArtworkUrlNormalizer.Normalize(now.Art?.Url);

        _currentContentItem = now.ContentItem;
        CanSavePreset = !now.IsStandby
                        && now.ContentItem is not null
                        && now.ContentItem.IsPresetable
                        && !string.IsNullOrWhiteSpace(now.ContentItem.Location);
    }

    [RelayCommand]
    private async Task SaveAsPresetAsync()
    {
        if (_currentContentItem is null || !CanSavePreset)
            return;

        // Build "Preset N — existing-title" labels so the user can see
        // what each slot currently holds before picking one.
        var labels = new string[6];
        for (var i = 0; i < 6; i++)
        {
            var existing = Presets.FirstOrDefault(p => p.Id == i + 1);
            var name = existing is null || existing.IsEmpty
                ? "(empty)"
                : existing.Title;
            labels[i] = $"Preset {i + 1} — {name}";
        }

        var newName = string.IsNullOrWhiteSpace(_currentContentItem.ItemName)
            ? Source
            : _currentContentItem.ItemName;

        var picked = await _dialogs.ChooseAsync(
            $"Save \"{newName}\" to which preset?",
            "Cancel",
            labels);

        if (picked is null) return;

        // Parse the leading "Preset N — ..." back to N.
        var idx = Array.IndexOf(labels, picked);
        if (idx < 0) return;
        var slot = idx + 1;

        // Confirm overwrite when the slot already has content.
        var existingItem = Presets.FirstOrDefault(p => p.Id == slot);
        if (existingItem is not null && !existingItem.IsEmpty)
        {
            var overwrite = await _dialogs.ConfirmAsync(
                $"Overwrite preset {slot}?",
                $"Replace \"{existingItem.Title}\" with \"{newName}\"?",
                "Save",
                "Cancel");
            if (!overwrite) return;
        }

        using var activity = StartSpeakerAction(
            "soundtouch.preset.store",
            $"Save preset {slot}",
            currentActivity =>
            {
                currentActivity.SetTag("soundtouch.preset.id", slot);
                currentActivity.SetTag("soundtouch.content.title", newName);
                if (!string.IsNullOrWhiteSpace(_currentContentItem.Source))
                {
                    currentActivity.SetTag("soundtouch.content.source", _currentContentItem.Source);
                }
            });
        IsBusy = true;
        ErrorMessage = string.Empty;
        try
        {
            await _client.StorePresetAsync(slot, _currentContentItem);
            ClientTelemetry.RecordSuccess(activity);
            _logger.LogInformation(
                "Speaker action {SpeakerAction} completed for preset {PresetId} with content {ContentTitle}",
                "soundtouch.preset.store",
                slot,
                newName);
            StatusLabel = $"Saved to preset {slot}";
            await Task.Delay(400);
            await LoadPresetsAsync();
        }
        catch (Exception ex)
        {
            ClientTelemetry.RecordFailure(activity, ex);
            _logger.LogWarning(
                ex,
                "Speaker action {SpeakerAction} failed for preset {PresetId}",
                "soundtouch.preset.store",
                slot);
            ErrorMessage = $"Save preset failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadPresetsAsync()
    {
        try
        {
            var presets = await _client.GetPresetsAsync();
            var currentLocation = _currentContentItem?.Location;
            var currentItemName = _currentContentItem?.ItemName;
            var presetItems = new List<PresetViewItem>(capacity: 6);
            for (var i = 1; i <= 6; i++)
            {
                var p = presets.PresetList.FirstOrDefault(x => x.Id == i);
                var presetItem = p?.ContentItem;
                presetItems.Add(new PresetViewItem
                {
                    Id = i,
                    Title = presetItem?.ItemName ?? $"Preset {i}",
                    IsEmpty = presetItem == null
                              || string.IsNullOrEmpty(presetItem.ItemName),
                    IsCurrent = presetItem is not null
                                && !string.IsNullOrEmpty(presetItem.ItemName)
                                && (
                                    (!string.IsNullOrEmpty(currentLocation)
                                        && string.Equals(presetItem.Location, currentLocation, StringComparison.OrdinalIgnoreCase))
                                    || (!string.IsNullOrEmpty(currentItemName)
                                        && string.Equals(presetItem.ItemName, currentItemName, StringComparison.OrdinalIgnoreCase))),
                });
            }

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                Presets.Clear();
                foreach (var item in presetItems)
                {
                    Presets.Add(item);
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Preset list load failed; presets section may be stale.");
        }
    }

    private async Task LoadRecentsAsync()
    {
        try
        {
            var recents = await _client.GetRecentsAsync();
            // The speaker emits a fresh <recent/> per playback session,
            // including back-to-back duplicates when a stream rebuffers.
            // Dedupe by ContentItem.Location so the panel shows distinct
            // stations, ordered by most-recent first.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ordered = recents.Items
                .Where(r => r.ContentItem is not null
                            && !string.IsNullOrWhiteSpace(r.ContentItem.ItemName))
                .OrderByDescending(r => r.UtcTime)
                .ToList();
            var recentItems = new List<RecentViewItem>(capacity: Math.Min(ordered.Count, 12));
            foreach (var r in ordered)
            {
                var key = r.ContentItem!.Location ?? r.ContentItem.ItemName;
                if (!seen.Add(key)) continue;
                recentItems.Add(new RecentViewItem
                {
                    Title = r.ContentItem.ItemName,
                    Source = r.ContentItem.Source,
                    Location = r.ContentItem.Location,
                    Type = r.ContentItem.Type,
                    SourceAccount = r.ContentItem.SourceAccount,
                    ContainerArt = ArtworkUrlNormalizer.Normalize(r.ContentItem.ContainerArt),
                });
                if (recentItems.Count >= 12) break;
            }

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                Recents.Clear();
                foreach (var item in recentItems)
                {
                    Recents.Add(item);
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Recents load failed; recents section may be stale.");
        }
    }

    [RelayCommand]
    private async Task PlayRecentAsync(RecentViewItem? recent)
    {
        if (recent is null || string.IsNullOrEmpty(recent.Location)) return;
        var confirm = await _dialogs.ConfirmAsync(
            "Play this station?",
            $"Start playing \"{recent.Title}\" on the speaker?",
            "Play",
            "Cancel");
        if (!confirm) return;
        await SafeAsync(
            () => _client.SelectContentItemAsync(
                source: recent.Source ?? "URL",
                type: recent.Type ?? "stationurl",
                location: recent.Location,
                itemName: recent.Title,
                sourceAccount: recent.SourceAccount,
                containerArt: recent.ContainerArt,
                isPresetable: true),
            recent.Title,
            "soundtouch.content.play_recent",
            activity =>
            {
                activity.SetTag("soundtouch.content.title", recent.Title);
                activity.SetTag("soundtouch.content.source", recent.Source ?? "URL");
                activity.SetTag("soundtouch.content.type", recent.Type ?? "stationurl");
                activity.SetTag("soundtouch.action.origin", "recent");
            });
    }

    [RelayCommand]
    private async Task PlayPauseAsync()
    {
        await SafeAsync(() => _client.PlayPauseAsync(), "Play/Pause", "soundtouch.transport.play_pause");
    }

    [RelayCommand]
    private async Task PowerAsync()
    {
        var wasStandby = IsStandby;
        if (IsBusy)
            return;
        using var activity = StartSpeakerAction(
            wasStandby ? "soundtouch.transport.power_on" : "soundtouch.transport.power_off",
            wasStandby ? "Turn on" : "Turn off",
            currentActivity => currentActivity.SetTag("soundtouch.speaker.previous_standby", wasStandby));

        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            await _client.PowerAsync();
            IsStandby = !wasStandby;
            ClientTelemetry.RecordSuccess(activity);
            _logger.LogInformation(
                "Speaker action {SpeakerAction} completed against {SpeakerBaseUrl}",
                wasStandby ? "soundtouch.transport.power_on" : "soundtouch.transport.power_off",
                _client.BaseUrl);
            StatusLabel = IsStandby ? "Standby requested" : "Wake requested";
            await Task.Delay(IsStandby ? 1200 : 800);
            IsBusy = false;
            await RefreshAsync();
            return;
        }
        catch (Exception ex)
        {
            IsStandby = wasStandby;
            ClientTelemetry.RecordFailure(activity, ex);
            _logger.LogWarning(
                ex,
                "Speaker action {SpeakerAction} failed against {SpeakerBaseUrl}",
                wasStandby ? "soundtouch.transport.power_on" : "soundtouch.transport.power_off",
                _client.BaseUrl);
            ErrorMessage = $"{(wasStandby ? "Turn on" : "Turn off")} failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task VolumeUpAsync()
    {
        // Optimistic update: bump the displayed value immediately, send
        // the key command in the background. The WebSocket push will
        // confirm/correct the value — no spinner needed.
        VolumeLevel = Math.Min(100, VolumeLevel + 1);
        _lastLocalVolumeEdit = DateTime.UtcNow;
        await SafeOneShotAsync(() => _client.VolumeUpAsync(), "Volume up", "soundtouch.volume.increment");
    }

    [RelayCommand]
    private async Task VolumeDownAsync()
    {
        VolumeLevel = Math.Max(0, VolumeLevel - 1);
        _lastLocalVolumeEdit = DateTime.UtcNow;
        await SafeOneShotAsync(() => _client.VolumeDownAsync(), "Volume down", "soundtouch.volume.decrement");
    }

    // Slider coalescing — rapid drags update the "pending" target and
    // the in-flight worker keeps draining until the latest target has
    // been sent. Avoids queueing N HTTP calls when the user wiggles a
    // slider, but still always lands on the value they finally chose.
    private int? _pendingVolume;
    private bool _volumeSendInFlight;
    private int? _pendingBass;
    private bool _bassSendInFlight;

    public Task SetVolumeAsync(int level)
    {
        VolumeLevel = level;
        _lastLocalVolumeEdit = DateTime.UtcNow;
        _pendingVolume = level;
        return DrainVolumeAsync();
    }

    private async Task DrainVolumeAsync()
    {
        if (_volumeSendInFlight) return;
        _volumeSendInFlight = true;
        try
        {
            while (_pendingVolume is int target)
            {
                _pendingVolume = null;
                await SafeOneShotAsync(
                    () => _client.SetVolumeAsync(target),
                    $"Volume {target}",
                    "soundtouch.volume.set",
                    activity => activity.SetTag("soundtouch.volume.level", target));
            }
        }
        finally
        {
            _volumeSendInFlight = false;
        }
    }

    public Task SetBassAsync(int level)
    {
        if (!BassAvailable)
            return Task.CompletedTask;
        BassLevel = level;
        _lastLocalBassEdit = DateTime.UtcNow;
        _pendingBass = level;
        return DrainBassAsync();
    }

    private async Task DrainBassAsync()
    {
        if (_bassSendInFlight) return;
        _bassSendInFlight = true;
        try
        {
            while (_pendingBass is int target)
            {
                _pendingBass = null;
                await SafeOneShotAsync(
                    () => _client.SetBassAsync(target),
                    $"Bass {target}",
                    "soundtouch.audio.bass.set",
                    activity => activity.SetTag("soundtouch.audio.bass.level", target));
            }
        }
        finally
        {
            _bassSendInFlight = false;
        }
    }

    [RelayCommand]
    private async Task SelectPresetAsync(PresetViewItem? preset)
    {
        if (preset is null)
            return;
        if (preset.IsEmpty)
            return;
        await SafeAsync(
            () => _client.SelectPresetAsync(preset.Id),
            $"Preset {preset.Id}",
            "soundtouch.preset.select",
            activity => activity.SetTag("soundtouch.preset.id", preset.Id));
    }

    [RelayCommand]
    private async Task GoToBrowseAsync()
    {
        await Shell.Current.GoToAsync("browse");
    }

    [RelayCommand]
    private async Task GoToAboutAsync()
    {
        await Shell.Current.GoToAsync("about");
    }

    [RelayCommand]
    private void DismissError()
    {
        ErrorMessage = string.Empty;
    }

    private async Task SafeAsync(
        Func<Task> action,
        string label,
        string activityName,
        Action<Activity>? enrich = null)
    {
        if (IsBusy)
            return;
        using var activity = StartSpeakerAction(activityName, label, enrich);
        IsBusy = true;
        ErrorMessage = string.Empty;
        try
        {
            await action();
            ClientTelemetry.RecordSuccess(activity);
            _logger.LogInformation(
                "Speaker action {SpeakerAction} completed against {SpeakerBaseUrl}",
                activityName,
                _client.BaseUrl);
            StatusLabel = $"{label} sent";
            await Task.Delay(400);
            IsBusy = false;
            await RefreshAsync();
            return;
        }
        catch (Exception ex)
        {
            ClientTelemetry.RecordFailure(activity, ex);
            _logger.LogWarning(
                ex,
                "Speaker action {SpeakerAction} failed against {SpeakerBaseUrl}",
                activityName,
                _client.BaseUrl);
            ErrorMessage = $"{label} failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SafeOneShotAsync(
        Func<Task> action,
        string label,
        string activityName,
        Action<Activity>? enrich = null)
    {
        using var activity = StartSpeakerAction(activityName, label, enrich);
        ErrorMessage = string.Empty;
        try
        {
            await action();
            ClientTelemetry.RecordSuccess(activity);
            _logger.LogInformation(
                "Speaker action {SpeakerAction} completed against {SpeakerBaseUrl}",
                activityName,
                _client.BaseUrl);
            StatusLabel = $"{label} sent";
        }
        catch (Exception ex)
        {
            ClientTelemetry.RecordFailure(activity, ex);
            _logger.LogWarning(
                ex,
                "Speaker action {SpeakerAction} failed against {SpeakerBaseUrl}",
                activityName,
                _client.BaseUrl);
            ErrorMessage = $"{label} failed: {ex.Message}";
        }
    }

    private Activity? StartSpeakerAction(
        string activityName,
        string label,
        Action<Activity>? enrich = null)
    {
        var activity = ClientTelemetry.StartSpeakerAction(activityName, _client.BaseUrl, enrich);
        _logger.LogInformation(
            "Speaker action {SpeakerAction} started against {SpeakerBaseUrl}",
            activityName,
            _client.BaseUrl);
        activity?.SetTag("soundtouch.action.label", label);
        return activity;
    }
}

public partial class PresetViewItem : ObservableObject
{
    [ObservableProperty]
    private int _id;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _isCurrent;
}

public partial class RecentViewItem : ObservableObject
{
    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string? _source;

    [ObservableProperty]
    private string? _type;

    [ObservableProperty]
    private string? _location;

    [ObservableProperty]
    private string? _sourceAccount;

    [ObservableProperty]
    private string? _containerArt;
}
