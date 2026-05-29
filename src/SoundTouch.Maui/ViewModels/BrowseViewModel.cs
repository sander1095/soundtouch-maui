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

public enum BrowseSource
{
    TuneIn,
    RadioBrowser,
}

public partial class BrowseViewModel : ObservableObject
{
    private readonly BrowseService _browse;
    private readonly SoundTouchClient _speaker;
    private readonly IDialogService _dialogs;
    private readonly ILogger<BrowseViewModel> _logger;

    [ObservableProperty]
    private BrowseSource _source = BrowseSource.TuneIn;

    [ObservableProperty]
    private string _query = string.Empty;

    [ObservableProperty]
    private string _status = string.Empty;

    // True when Status represents a failure (red banner). False for
    // informational/success messages (blue banner). Defaults to true so
    // callers that don't set it explicitly still get the error styling.
    [ObservableProperty]
    private bool _isStatusError = true;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _crumbsLabel = "Top";

    [ObservableProperty]
    private bool _canGoBack;

    public ObservableCollection<BrowseRow> Results { get; } = new();

    // Stack of navigate tokens (TuneIn only) so we can pop on "Back"
    private readonly Stack<string?> _tuneInPath = new();

    private void UpdateCanGoBack() =>
        CanGoBack = Source == BrowseSource.TuneIn && _tuneInPath.Count > 1;

    public BrowseViewModel(BrowseService browse, SoundTouchClient speaker, IDialogService dialogs, ILogger<BrowseViewModel> logger)
    {
        _browse = browse;
        _speaker = speaker;
        _dialogs = dialogs;
        _logger = logger;
    }

    [RelayCommand]
    public async Task LoadInitialAsync()
    {
        if (Source == BrowseSource.TuneIn)
        {
            _tuneInPath.Clear();
            _tuneInPath.Push(null);
            await LoadTuneInAsync(null);
        }
        else
        {
            Results.Clear();
            CrumbsLabel = "RadioBrowser — enter a search above";
        }
        UpdateCanGoBack();
    }

    private void SetError(string message)
    {
        IsStatusError = true;
        Status = message;
    }

    private void SetInfo(string message)
    {
        IsStatusError = false;
        Status = message;
    }

    [RelayCommand]
    private async Task SwitchSourceAsync(string sourceName)
    {
        if (!Enum.TryParse<BrowseSource>(sourceName, true, out var src))
            return;
        Source = src;
        Query = string.Empty;
        Results.Clear();
        Status = string.Empty;
        await LoadInitialAsync();
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(Query))
            return;
        if (IsBusy) return;
        IsBusy = true;
        Status = string.Empty;
        try
        {
            if (Source == BrowseSource.TuneIn)
            {
                var resp = await _browse.TuneInSearchAsync(Query.Trim());
                var rows = BuildRowsFromBmx(resp);
                CrumbsLabel = $"TuneIn search: {Query}";
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    Results.Clear();
                    foreach (var row in rows)
                    {
                        Results.Add(row);
                    }
                });
            }
            else
            {
                var stations = await _browse.RadioBrowserSearchAsync(Query.Trim());
                var rows = stations.Select(BrowseRow.FromRadioBrowser).ToList();
                CrumbsLabel = $"RadioBrowser search: {Query} ({stations.Count} results)";
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    Results.Clear();
                    foreach (var row in rows)
                    {
                        Results.Add(row);
                    }
                });
            }

            if (Results.Count == 0)
                SetInfo("No results.");
        }
        catch (Exception ex)
        {
            SetError($"Search failed: {ex.Message}");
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

    [RelayCommand]
    private async Task BackAsync()
    {
        if (Source != BrowseSource.TuneIn) return;
        if (_tuneInPath.Count <= 1) return;
        _tuneInPath.Pop();
        var prev = _tuneInPath.Peek();
        await LoadTuneInAsync(prev);
        UpdateCanGoBack();
    }

    [RelayCommand]
    private async Task RowTappedAsync(BrowseRow? row)
    {
        if (row is null) return;
        if (IsBusy) return;

        if (row.IsNavigable && Source == BrowseSource.TuneIn)
        {
            IsBusy = true;
            try
            {
                _tuneInPath.Push(row.NavigateToken);
                await LoadTuneInAsync(row.NavigateToken);
                UpdateCanGoBack();
            }
            finally
            {
                IsBusy = false;
            }
            return;
        }

        if (!row.IsPlayable)
        {
            SetError("This item isn't playable.");
            return;
        }

        // Confirm before playing — the user explicitly said the agent
        // shouldn't trigger playback unprompted.
        var confirm = await _dialogs.ConfirmAsync(
            "Play this station?",
            $"Start playing \"{row.Title}\" on the speaker?",
            "Play",
            "Cancel");
        if (!confirm) return;

        IsBusy = true;
        Status = string.Empty;
        using var activity = StartSpeakerAction(
            "soundtouch.content.play_browse_result",
            row.Title,
            currentActivity =>
            {
                currentActivity.SetTag("soundtouch.content.title", row.Title);
                currentActivity.SetTag("soundtouch.content.source", row.Origin == BrowseSource.TuneIn ? "TUNEIN" : "URL");
                currentActivity.SetTag("soundtouch.content.type", row.PlaybackType ?? "stationurl");
                currentActivity.SetTag("soundtouch.action.origin", row.Origin.ToString());
            });
        try
        {
            if (row.Origin == BrowseSource.TuneIn)
            {
                await _speaker.SelectContentItemAsync(
                    source: "TUNEIN",
                    type: row.PlaybackType ?? "stationurl",
                    location: row.PlaybackHref!,
                    itemName: row.Title,
                    containerArt: row.ImageUrl,
                    isPresetable: true);
            }
            else
            {
                await _speaker.SelectContentItemAsync(
                    source: "URL",
                    type: "stationurl",
                    location: row.PlaybackHref!,
                    itemName: row.Title,
                    containerArt: row.ImageUrl,
                    isPresetable: true);
            }

            ClientTelemetry.RecordSuccess(activity);
            _logger.LogInformation(
                "Speaker action {SpeakerAction} completed for browse result {ContentTitle}",
                "soundtouch.content.play_browse_result",
                row.Title);
            SetInfo($"Sent: {row.Title}");
            IsBusy = false;
            // Pop back to the player so the user sees the new now-playing
            // state instead of being stranded on the browse list.
            await Shell.Current.GoToAsync("..");
            return;
        }
        catch (Exception ex)
        {
            ClientTelemetry.RecordFailure(activity, ex);
            _logger.LogWarning(
                ex,
                "Speaker action {SpeakerAction} failed for browse result {ContentTitle}",
                "soundtouch.content.play_browse_result",
                row.Title);
            SetError($"Play failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadTuneInAsync(string? token)
    {
        IsBusy = true;
        Status = string.Empty;
        try
        {
            var resp = await _browse.TuneInBrowseAsync(token);
            var rows = BuildRowsFromBmx(resp);
            CrumbsLabel = string.IsNullOrEmpty(token) ? "TuneIn — Top" : "TuneIn";
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                Results.Clear();
                foreach (var row in rows)
                {
                    Results.Add(row);
                }
            });
        }
        catch (Exception ex)
        {
            SetError($"Load failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static List<BrowseRow> BuildRowsFromBmx(BmxNavResponse? resp)
    {
        var rows = new List<BrowseRow>();
        if (resp?.Sections is null) return rows;
        foreach (var section in resp.Sections)
        {
            if (section is null) continue;
            // Render section name as a non-tappable separator if present
            if (!string.IsNullOrWhiteSpace(section.Name))
            {
                rows.Add(BrowseRow.Header(section.Name));
            }
            if (section.Items is null) continue;
            foreach (var item in section.Items)
            {
                if (item is null) continue;
                rows.Add(BrowseRow.FromBmx(item));
            }
        }

        return rows;
    }

    private Activity? StartSpeakerAction(
        string activityName,
        string label,
        Action<Activity>? enrich = null)
    {
        var activity = ClientTelemetry.StartSpeakerAction(activityName, _speaker.BaseUrl, enrich);
        _logger.LogInformation(
            "Speaker action {SpeakerAction} started against {SpeakerBaseUrl}",
            activityName,
            _speaker.BaseUrl);
        activity?.SetTag("soundtouch.action.label", label);
        return activity;
    }
}

public partial class BrowseRow : ObservableObject
{
    [ObservableProperty]
    private BrowseSource _origin;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _subtitle = string.Empty;

    [ObservableProperty]
    private string? _imageUrl;

    [ObservableProperty]
    private string? _playbackHref;

    [ObservableProperty]
    private string? _playbackType;

    [ObservableProperty]
    private string? _navigateToken;

    [ObservableProperty]
    private bool _isHeader;

    public bool IsPlayable => !string.IsNullOrEmpty(PlaybackHref);
    public bool IsNavigable => !string.IsNullOrEmpty(NavigateToken);
    public bool IsTappable => IsPlayable || IsNavigable;

    public static BrowseRow Header(string text) => new()
    {
        Title = text,
        IsHeader = true,
    };

    public static BrowseRow FromBmx(BmxItem item) => new()
    {
        Origin = BrowseSource.TuneIn,
        Title = item.Name,
        Subtitle = item.Subtitle ?? string.Empty,
        ImageUrl = ArtworkUrlNormalizer.Normalize(item.ImageUrl),
        PlaybackHref = item.PlaybackHref,
        PlaybackType = item.PlaybackType,
        // Keep just the trailing token from /v1/navigate/...; BrowseService
        // knows how to interpret plain, /sub/, and /profiles/ tokens directly.
        NavigateToken = ExtractNavigateToken(item.NavigateHref),
    };

    public static BrowseRow FromRadioBrowser(RadioBrowserStation s) => new()
    {
        Origin = BrowseSource.RadioBrowser,
        Title = s.Name,
        Subtitle = s.Subtitle,
        ImageUrl = string.IsNullOrEmpty(s.Favicon) ? null : ArtworkUrlNormalizer.Normalize(s.Favicon),
        PlaybackHref = s.StreamUrl,
        PlaybackType = "stationurl",
    };

    private static string? ExtractNavigateToken(string? href)
    {
        if (string.IsNullOrEmpty(href)) return null;
        // hrefs come back like "/v1/navigate/{token}" or
        // "/v1/navigate/sub/{n}/{token}" — we just pass the trailing
        // path through to TuneInBrowseAsync.
        const string prefix = "/v1/navigate/";
        if (href.StartsWith(prefix)) return href[prefix.Length..];
        return href;
    }
}
