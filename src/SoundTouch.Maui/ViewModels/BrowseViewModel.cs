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
    private readonly SpeakerStateTracker _stateTracker;
    private readonly SpeakerRecovery _recovery;
    private readonly ILogger<BrowseViewModel> _logger;

    [ObservableProperty]
    public partial bool InvalidSourceDetected { get; set; }

    [ObservableProperty]
    public partial BrowseSource Source { get; set; } = BrowseSource.TuneIn;

    [ObservableProperty]
    public partial string Query { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string CrumbsLabel { get; set; } = "Top";

    [ObservableProperty]
    public partial bool CanGoBack { get; set; }

    [ObservableProperty]
    public partial string EmptyStateMessage { get; set; } = string.Empty;

    public ObservableCollection<BrowseRow> Results { get; } = new();

    // Stack of navigate tokens (TuneIn only) so we can pop on "Back"
    private readonly Stack<string?> _tuneInPath = new();

    // Capabilities of the current speaker, used to pre-filter incompatible
    // streams. Populated lazily from /info on first load and cached for the
    // page lifetime; falls back to conservative defaults.
    public SpeakerCapabilities SpeakerCapabilities { get; private set; } =
        SpeakerCapabilities.Default;
    private bool _capabilitiesLoaded;

    private void UpdateCanGoBack() =>
        CanGoBack = Source == BrowseSource.TuneIn && _tuneInPath.Count > 1;

    public BrowseViewModel(
        BrowseService browse,
        SoundTouchClient speaker,
        IDialogService dialogs,
        SpeakerStateTracker stateTracker,
        SpeakerRecovery recovery,
        ILogger<BrowseViewModel> logger
    )
    {
        _browse = browse;
        _speaker = speaker;
        _dialogs = dialogs;
        _stateTracker = stateTracker;
        _recovery = recovery;
        _logger = logger;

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
            ActivityKind.Internal
        );
        activity?.SetTag("soundtouch.ui.page", "browse");

        try
        {
            var outcome = await _recovery.RecoverAsync();
            activity?.SetTag("soundtouch.recover.action", outcome.Action.ToString());
            _logger.LogInformation(
                "Fix speaker action completed: {Action} ({Detail})",
                outcome.Action,
                outcome.Detail ?? "(none)"
            );
            ShowStatus(
                outcome.Action switch
                {
                    SpeakerRecoveryAction.RestoredSnapshot => "Speaker restored.",
                    SpeakerRecoveryAction.UsedPreset1 => "Speaker recovered via Preset 1.",
                    SpeakerRecoveryAction.ForcedStandby => "Speaker turned off.",
                    _ => "Recovery attempted.",
                }
            );
        }
        catch (Exception ex)
        {
            ClientTelemetry.RecordFailure(activity, ex);
            _logger.LogWarning(ex, "Fix speaker action threw.");
            ShowError($"Fix failed: {ex.Message}");
        }
    }

    [RelayCommand]
    public async Task LoadInitialAsync()
    {
        await EnsureSpeakerCapabilitiesAsync();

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
            EmptyStateMessage = "Search RadioBrowser above to find a station.";
        }
        UpdateCanGoBack();
    }

    private async Task EnsureSpeakerCapabilitiesAsync()
    {
        if (_capabilitiesLoaded)
            return;
        try
        {
            var info = await _speaker.GetInfoAsync();
            SpeakerCapabilities = SpeakerCapabilitiesCatalog.For(info.Type);
            _logger.LogInformation(
                "Resolved speaker capabilities for {DeviceType}: codecs={SupportedCodecs}, hls={SupportsHls}",
                info.Type,
                string.Join(",", SpeakerCapabilities.SupportedCodecs),
                SpeakerCapabilities.SupportsHls
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Could not load speaker /info for capability detection; using defaults."
            );
            SpeakerCapabilities = SpeakerCapabilities.Default;
        }
        finally
        {
            _capabilitiesLoaded = true;
        }
    }

    [RelayCommand]
    private async Task SwitchSourceAsync(string sourceName)
    {
        if (!Enum.TryParse<BrowseSource>(sourceName, true, out var src))
            return;
        Source = src;
        Query = string.Empty;
        Results.Clear();
        ClearFeedback();
        EmptyStateMessage = string.Empty;
        await LoadInitialAsync();
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(Query))
            return;
        if (IsBusy)
            return;
        IsBusy = true;
        ClearFeedback();
        EmptyStateMessage = string.Empty;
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

                if (rows.Count == 0)
                {
                    EmptyStateMessage = $"No TuneIn stations found for \"{Query}\".";
                }
            }
            else
            {
                var stations = await _browse.RadioBrowserSearchAsync(
                    Query.Trim(),
                    SpeakerCapabilities
                );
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

                if (rows.Count == 0)
                {
                    EmptyStateMessage = $"No RadioBrowser stations found for \"{Query}\".";
                }
            }
        }
        catch (Exception ex)
        {
            ShowError($"Search failed: {ex.Message}");
            if (Source == BrowseSource.RadioBrowser)
            {
                EmptyStateMessage =
                    $"RadioBrowser search for \"{Query}\" failed. Check the connection and try again.";
            }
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
    private void DismissError()
    {
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private async Task BackAsync()
    {
        if (Source != BrowseSource.TuneIn)
            return;
        if (_tuneInPath.Count <= 1)
            return;
        _tuneInPath.Pop();
        var prev = _tuneInPath.Peek();
        await LoadTuneInAsync(prev);
        UpdateCanGoBack();
    }

    [RelayCommand]
    private async Task RowTappedAsync(BrowseRow? row)
    {
        if (row is null)
            return;
        if (IsBusy)
            return;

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
            ShowError("This item isn't playable.");
            return;
        }

        // Confirm before playing — the user explicitly said the agent
        // shouldn't trigger playback unprompted.
        var confirm = await _dialogs.ConfirmAsync(
            "Play this station?",
            $"Start playing \"{row.Title}\" on the speaker?",
            "Play",
            "Cancel"
        );
        if (!confirm)
            return;

        IsBusy = true;
        ClearFeedback();
        using var activity = StartSpeakerAction(
            "soundtouch.content.play_browse_result",
            row.Title,
            currentActivity =>
            {
                currentActivity.SetTag("soundtouch.content.title", row.Title);
                currentActivity.SetTag(
                    "soundtouch.content.source",
                    row.Origin == BrowseSource.TuneIn ? "TUNEIN" : "LOCAL_INTERNET_RADIO"
                );
                currentActivity.SetTag("soundtouch.content.type", row.PlaybackType ?? "stationurl");
                currentActivity.SetTag("soundtouch.action.origin", row.Origin.ToString());
                if (row.Origin == BrowseSource.RadioBrowser)
                {
                    currentActivity.SetTag(
                        "soundtouch.content.radio_browser.is_hls",
                        row.RadioBrowserIsHls
                    );
                }
            }
        );
        try
        {
            if (row.Origin == BrowseSource.TuneIn)
            {
                var preflight = await _browse.PreflightTuneInPlaybackAsync(row.PlaybackHref!);
                activity?.SetTag("soundtouch.content.tunein.preflight.reason", preflight.Reason);
                activity?.SetTag(
                    "soundtouch.content.tunein.preflight.is_direct",
                    preflight.IsDirect
                );
                if (!string.IsNullOrWhiteSpace(preflight.PlaylistType))
                {
                    activity?.SetTag(
                        "soundtouch.content.tunein.preflight.playlist_type",
                        preflight.PlaylistType
                    );
                }
                if (!string.IsNullOrWhiteSpace(preflight.ResolvedUrl))
                {
                    activity?.SetTag(
                        "soundtouch.content.tunein.preflight.resolved_url",
                        preflight.ResolvedUrl
                    );
                }

                if (!preflight.IsPlayable)
                {
                    var preflightFailure = new InvalidOperationException(
                        preflight.FailureMessage ?? "TuneIn playback is unavailable."
                    );
                    ClientTelemetry.RecordFailure(activity, preflightFailure);
                    _logger.LogWarning(
                        "Blocked TuneIn playback for {ContentTitle}: {Reason} ({ResolvedUrl})",
                        row.Title,
                        preflight.Reason,
                        preflight.ResolvedUrl ?? "n/a"
                    );
                    ShowError(preflight.FailureMessage ?? "TuneIn playback is unavailable.");
                    return;
                }

                await _speaker.SelectContentItemAsync(
                    source: "TUNEIN",
                    type: row.PlaybackType ?? "stationurl",
                    location: row.PlaybackHref!,
                    itemName: row.Title,
                    containerArt: row.ImageUrl,
                    isPresetable: true
                );
            }
            else
            {
                activity?.SetTag(
                    "soundtouch.content.radio_browser.proxy_location",
                    row.PlaybackHref
                );
                activity?.SetTag("soundtouch.content.radio_browser.is_hls", row.RadioBrowserIsHls);

                await _speaker.SelectContentItemAsync(
                    source: "LOCAL_INTERNET_RADIO",
                    type: "stationurl",
                    location: row.PlaybackHref!,
                    itemName: row.Title,
                    containerArt: row.ImageUrl,
                    isPresetable: true
                );
            }

            // Defense-in-depth: the /select request itself returns 200 OK even
            // when the speaker can't actually play the stream. Watch
            // /now_playing for a few seconds and surface INVALID_SOURCE so
            // the user always gets feedback, regardless of which preflight
            // we may have missed.
            var outcome = await _speaker.WaitForPlaybackOutcomeAsync();
            activity?.SetTag("soundtouch.content.playback_outcome", outcome.Kind.ToString());
            activity?.SetTag("soundtouch.content.playback_source", outcome.Source);
            activity?.SetTag("soundtouch.content.playback_status", outcome.PlayStatus);

            if (outcome.Kind == PlaybackOutcomeKind.InvalidSource)
            {
                var invalidSourceFailure = new InvalidOperationException(
                    $"The speaker could not play \"{row.Title}\" and reported INVALID_SOURCE."
                );
                ClientTelemetry.RecordFailure(activity, invalidSourceFailure);
                _logger.LogWarning(
                    "Speaker reported INVALID_SOURCE after /select for {ContentTitle}",
                    row.Title
                );
                ShowError(
                    $"The speaker rejected \"{row.Title}\" (INVALID_SOURCE). The stream may be offline or in an unsupported format."
                );
                return;
            }

            ClientTelemetry.RecordSuccess(activity);
            _logger.LogInformation(
                "Speaker action {SpeakerAction} completed for browse result {ContentTitle}",
                "soundtouch.content.play_browse_result",
                row.Title
            );
            ShowStatus($"Sent: {row.Title}");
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
                row.Title
            );
            ShowError($"Play failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadTuneInAsync(string? token)
    {
        IsBusy = true;
        ClearFeedback();
        EmptyStateMessage = string.Empty;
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
            ShowError($"Load failed: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static List<BrowseRow> BuildRowsFromBmx(BmxNavResponse? resp)
    {
        var rows = new List<BrowseRow>();
        if (resp?.Sections is null)
            return rows;
        foreach (var section in resp.Sections)
        {
            if (section is null)
                continue;
            // Render section name as a non-tappable separator if present
            if (!string.IsNullOrWhiteSpace(section.Name))
            {
                rows.Add(BrowseRow.Header(section.Name));
            }
            if (section.Items is null)
                continue;
            foreach (var item in section.Items)
            {
                if (item is null)
                    continue;
                rows.Add(BrowseRow.FromBmx(item));
            }
        }

        return rows;
    }

    private Activity? StartSpeakerAction(
        string activityName,
        string label,
        Action<Activity>? enrich = null
    )
    {
        var activity = ClientTelemetry.StartSpeakerAction(activityName, _speaker.BaseUrl, enrich);
        _logger.LogInformation(
            "Speaker action {SpeakerAction} started against {SpeakerBaseUrl}",
            activityName,
            _speaker.BaseUrl
        );
        activity?.SetTag("soundtouch.action.label", label);
        return activity;
    }

    private void ClearFeedback()
    {
        Status = string.Empty;
        ErrorMessage = string.Empty;
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        Status = string.Empty;
    }

    private void ShowStatus(string message)
    {
        Status = message;
        ErrorMessage = string.Empty;
    }
}

public partial class BrowseRow : ObservableObject
{
    [ObservableProperty]
    public partial BrowseSource Origin { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Subtitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? ImageUrl { get; set; }

    [ObservableProperty]
    public partial string? PlaybackHref { get; set; }

    [ObservableProperty]
    public partial string? PlaybackType { get; set; }

    [ObservableProperty]
    public partial string? NavigateToken { get; set; }

    [ObservableProperty]
    public partial bool IsHeader { get; set; }

    [ObservableProperty]
    public partial bool RadioBrowserIsHls { get; set; }

    public bool IsPlayable => !string.IsNullOrEmpty(PlaybackHref);
    public bool IsNavigable => !string.IsNullOrEmpty(NavigateToken);
    public bool IsTappable => IsPlayable || IsNavigable;
    public bool HasActionButton => !IsHeader && (IsPlayable || IsNavigable);
    public string ActionButtonText =>
        IsPlayable ? "Play"
        : IsNavigable ? "Open"
        : string.Empty;
    public string ActionButtonDescription =>
        IsPlayable ? $"Play {Title}"
        : IsNavigable ? $"Open {Title}"
        : string.Empty;

    public static BrowseRow Header(string text) => new() { Title = text, IsHeader = true };

    public static BrowseRow FromBmx(BmxItem item) =>
        new()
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

    public static BrowseRow FromRadioBrowser(RadioBrowserStation s) =>
        new()
        {
            Origin = BrowseSource.RadioBrowser,
            Title = s.Name,
            Subtitle = s.Subtitle,
            ImageUrl = string.IsNullOrEmpty(s.Favicon)
                ? null
                : ArtworkUrlNormalizer.Normalize(s.Favicon),
            PlaybackHref = s.PlaybackLocation,
            PlaybackType = "stationurl",
            RadioBrowserIsHls = s.Hls == 1,
        };

    private static string? ExtractNavigateToken(string? href)
    {
        if (string.IsNullOrEmpty(href))
            return null;
        // hrefs come back like "/v1/navigate/{token}" or
        // "/v1/navigate/sub/{n}/{token}" — we just pass the trailing
        // path through to TuneInBrowseAsync.
        const string prefix = "/v1/navigate/";
        if (href.StartsWith(prefix))
            return href[prefix.Length..];
        return href;
    }
}
