using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SoundTouchMaui.Models;

namespace SoundTouchMaui.Services;

// Browses TuneIn via the speaker's soundtouch-service (port 8000)
// and RadioBrowser via radio-browser.info's public JSON API directly.
//
// TuneIn flow:
//   /bmx/tunein/v1/navigate                 → top-level categories
//   /bmx/tunein/v1/navigate/{encodedToken}  → drill in
//   /bmx/tunein/v1/search?q={query}         → search
//
// Items expose either a `bmx_navigate` link (drill in) or a
// `bmx_playback` link (a playable station). Playback URLs are
// relative to /bmx/tunein, e.g. /v1/playback/station/s182075,
// and we resolve them to absolute URLs the speaker can fetch.
public class BrowseService
{
    public const string HttpClientName = "soundtouch-browse";

    private readonly HttpClient _http;
    private readonly ILogger<BrowseService> _logger;
    private string _soundTouchServiceBase = string.Empty;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public BrowseService(IHttpClientFactory httpFactory, ILogger<BrowseService> logger)
    {
        _http = httpFactory.CreateClient(HttpClientName);
        _logger = logger;
    }

    // Configure the soundtouch-service base URL — defaults to the speaker
    // host on port 8000 (the convention used by AfterTouch). Call this
    // after the user has connected via SetupPage.
    public void Configure(string host, int soundTouchServicePort = 8000)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Host required", nameof(host));
        _soundTouchServiceBase = $"http://{host}:{soundTouchServicePort}";
    }

    public string SoundTouchServiceBase => _soundTouchServiceBase;

    // ---- TuneIn ----

    public Task<BmxNavResponse> TuneInBrowseAsync(string? token = null, CancellationToken ct = default)
    {
        EnsureConfigured();
        var url = string.IsNullOrEmpty(token)
            ? $"{_soundTouchServiceBase}/bmx/tunein/v1/navigate"
            : $"{_soundTouchServiceBase}/bmx/tunein/v1/navigate/{token}";
        return GetJsonAsync<BmxNavResponse>(url, ct);
    }

    public Task<BmxNavResponse> TuneInSearchAsync(string query, CancellationToken ct = default)
    {
        EnsureConfigured();
        var url = $"{_soundTouchServiceBase}/bmx/tunein/v1/search?q={Uri.EscapeDataString(query)}";
        return GetJsonAsync<BmxNavResponse>(url, ct);
    }

    // Turn a /bmx/tunein-relative playback href into the absolute URL
    // the speaker should fetch from. The speaker is the same machine
    // serving /bmx/tunein, so the *_soundTouchServiceBase host works
    // regardless of who's asking.
    public string ResolveTuneInPlaybackUrl(string href)
    {
        EnsureConfigured();
        var trimmed = href.StartsWith('/') ? href : "/" + href;
        return $"{_soundTouchServiceBase}/bmx/tunein{trimmed}";
    }

    // ---- RadioBrowser ----
    //
    // radio-browser.info is a public, unauthenticated JSON API. We hit
    // it directly from the app — no proxy on the speaker is required.

    private const string RadioBrowserBase = "https://de1.api.radio-browser.info/json";

    public async Task<List<RadioBrowserStation>> RadioBrowserSearchAsync(string query, int limit = 30, CancellationToken ct = default)
    {
        var url = $"{RadioBrowserBase}/stations/search?name={Uri.EscapeDataString(query)}&limit={limit}&order=clickcount&reverse=true&hidebroken=true";
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd("AfterTouch-MAUI/1.0");
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var stations = await resp.Content.ReadFromJsonAsync<List<RadioBrowserStation>>(JsonOpts, ct);
        return stations ?? new List<RadioBrowserStation>();
    }

    // ---- internals ----

    private async Task<T> GetJsonAsync<T>(string url, CancellationToken ct)
    {
        using var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        var value = await resp.Content.ReadFromJsonAsync<T>(JsonOpts, ct)
                    ?? throw new InvalidOperationException($"Empty JSON response from {url}");
        return value;
    }

    private void EnsureConfigured()
    {
        if (string.IsNullOrEmpty(_soundTouchServiceBase))
            throw new InvalidOperationException("BrowseService not configured. Call Configure(host).");
    }
}
