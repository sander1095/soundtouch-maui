using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using SoundTouchMaui.Models;
using SoundTouchMaui.Services;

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
        // Auto-configure BrowseService from the SoundTouchClient's host
        if (string.IsNullOrEmpty(_browse.SoundTouchServiceBase))
        {
            // _speaker.BaseUrl is like "http://192.168.178.31:8090"; pull out the host.
            var uri = new Uri(_speaker.BaseUrl);
            _browse.Configure(uri.Host);
        }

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
                Status = "No results.";
        }
        catch (Exception ex)
        {
            Status = $"Search failed: {ex.Message}";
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
            Status = "This item isn't playable.";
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
        try
        {
            if (row.Origin == BrowseSource.TuneIn)
            {
                var location = _browse.ResolveTuneInPlaybackUrl(row.PlaybackHref!);
                await _speaker.SelectContentItemAsync(
                    source: "TUNEIN",
                    type: row.PlaybackType ?? "stationurl",
                    location: location,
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
            Status = $"Sent: {row.Title}";
        }
        catch (Exception ex)
        {
            Status = $"Play failed: {ex.Message}";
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
            Status = $"Load failed: {ex.Message}";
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
        ImageUrl = item.ImageUrl,
        PlaybackHref = item.PlaybackHref,
        PlaybackType = item.PlaybackType,
        // The navigate href is a relative path like
        // /v1/navigate/{base64}; we keep just the trailing token so
        // BrowseService can stitch the URL back together.
        NavigateToken = ExtractNavigateToken(item.NavigateHref),
    };

    public static BrowseRow FromRadioBrowser(RadioBrowserStation s) => new()
    {
        Origin = BrowseSource.RadioBrowser,
        Title = s.Name,
        Subtitle = s.Subtitle,
        ImageUrl = string.IsNullOrEmpty(s.Favicon) ? null : s.Favicon,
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
