using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SoundTouchMaui.Models;

namespace SoundTouchMaui.Services;

// Browses TuneIn and RadioBrowser directly from the MAUI app, matching
// soundtouch-web's architecture: browse/search runs against public APIs,
// and playback is still sent straight to the speaker's /select endpoint.
public class BrowseService
{
    public const string HttpClientName = "soundtouch-browse";
    private const string TuneInNavigateRoot = "https://opml.radiotime.com/?render=json&formats=mp3,aac,ogg";
    private const string TuneInSearchBase = "https://api.radiotime.com/profiles?fulltextsearch=true&version=1.3&formats=mp3,aac,ogg&query=";
    private const string TuneInStreamBase = "https://opml.radiotime.com/Tune.ashx?id={0}&formats={1}&render=json";
    private const string DefaultTuneInStreamFormats = "mp3,aac,ogg";
    private const string RadioBrowserBase = "https://all.api.radio-browser.info/json";

    private readonly HttpClient _http;
    private readonly ILogger<BrowseService> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public BrowseService(IHttpClientFactory httpFactory, ILogger<BrowseService> logger)
    {
        _http = httpFactory.CreateClient(HttpClientName);
        _logger = logger;
    }

    // ---- TuneIn ----

    public async Task<BmxNavResponse> TuneInBrowseAsync(string? token = null, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(token))
        {
            return await CreateTuneInNavigateResponseAsync(
                encodedUri: null,
                tuneInUri: TuneInNavigateRoot,
                subsection: null,
                includeSearchLink: true,
                ct);
        }

        if (token.StartsWith("profiles/", StringComparison.OrdinalIgnoreCase))
        {
            var encodedProfileUri = token["profiles/".Length..];
            var slash = encodedProfileUri.LastIndexOf('/');
            if (slash >= 0)
            {
                encodedProfileUri = encodedProfileUri[(slash + 1)..];
            }

            return await TuneInNavigateProfileAsync(encodedProfileUri, ct);
        }

        int? subsection = null;
        var encodedUri = token;
        if (token.StartsWith("sub/", StringComparison.OrdinalIgnoreCase))
        {
            var nextSlash = token.IndexOf('/', "sub/".Length);
            if (nextSlash > 0 && int.TryParse(token["sub/".Length..nextSlash], out var parsedSubsection))
            {
                subsection = parsedSubsection;
                encodedUri = token[(nextSlash + 1)..];
            }
        }

        var tuneInUri = DecodeBase64Url(encodedUri);
        return await CreateTuneInNavigateResponseAsync(
            encodedUri,
            tuneInUri,
            subsection,
            includeSearchLink: false,
            ct);
    }

    public async Task<BmxNavResponse> TuneInSearchAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new ArgumentException("Search query required", nameof(query));
        }

        using var document = await GetJsonDocumentAsync($"{TuneInSearchBase}{Uri.EscapeDataString(query)}", ct);
        var response = new BmxNavResponse
        {
            Links = new BmxLinks
            {
                Self = new BmxLink { Href = $"/v1/search?q={Uri.EscapeDataString(query)}" },
            },
        };

        foreach (var item in GetArray(document.RootElement, "Items", "body"))
        {
            response.Sections ??= new List<BmxSection>();
            response.Sections.Add(ParseTuneInSearchSection(item, response.Sections.Count, query));
        }

        return response;
    }

    // ---- RadioBrowser ----

    public async Task<List<RadioBrowserStation>> RadioBrowserSearchAsync(
        string query,
        SpeakerCapabilities? capabilities = null,
        int limit = 30,
        CancellationToken ct = default)
    {
        // Ask for more than `limit` because we'll drop incompatible stations
        // client-side (RadioBrowser doesn't expose an `hls=0` filter).
        var apiLimit = Math.Max(limit * 2, limit + 10);
        var url = $"{RadioBrowserBase}/stations/search?name={Uri.EscapeDataString(query)}&limit={apiLimit}&order=clickcount&reverse=true&hidebroken=true";
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd("AfterTouch-MAUI/1.0");
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var stations = await resp.Content.ReadFromJsonAsync<List<RadioBrowserStation>>(JsonOpts, ct)
                       ?? new List<RadioBrowserStation>();

        return FilterCompatibleRadioBrowserStations(stations, capabilities ?? SpeakerCapabilities.Default, limit);
    }

    internal static List<RadioBrowserStation> FilterCompatibleRadioBrowserStations(
        IEnumerable<RadioBrowserStation> stations,
        SpeakerCapabilities capabilities,
        int limit)
    {
        var result = new List<RadioBrowserStation>(limit);
        foreach (var station in stations)
        {
            if (!capabilities.SupportsHls && station.Hls == 1)
            {
                continue;
            }

            if (!capabilities.SupportsCodec(station.Codec))
            {
                continue;
            }

            if (!capabilities.SupportsIndirectPlaylists)
            {
                var playlistType = GuessPlaylistType(station.StreamUrl);
                if (!string.IsNullOrEmpty(playlistType))
                {
                    continue;
                }
            }

            result.Add(station);
            if (result.Count >= limit)
            {
                break;
            }
        }

        return result;
    }

    public RadioBrowserPlaybackPreflightResult PreflightRadioBrowserPlayback(
        string streamUrl,
        bool isHls,
        SpeakerCapabilities? capabilities = null)
    {
        var caps = capabilities ?? SpeakerCapabilities.Default;

        if (string.IsNullOrWhiteSpace(streamUrl))
        {
            return RadioBrowserPlaybackPreflightResult.Block(
                "RadioBrowser did not return a playable stream URL for this station.",
                reason: "no_stream_url");
        }

        if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return RadioBrowserPlaybackPreflightResult.Block(
                "RadioBrowser returned a stream URL the speaker cannot use.",
                reason: "invalid_stream_url",
                resolvedUrl: streamUrl);
        }

        var playlistType = GuessPlaylistType(streamUrl);
        var hlsByExtension = string.Equals(playlistType, "m3u8", StringComparison.OrdinalIgnoreCase);

        if (!caps.SupportsHls && (isHls || hlsByExtension))
        {
            return RadioBrowserPlaybackPreflightResult.Block(
                "This RadioBrowser station streams over HLS, which this speaker cannot play. Try a different station.",
                reason: "hls_not_supported",
                resolvedUrl: streamUrl,
                playlistType: playlistType);
        }

        if (!caps.SupportsIndirectPlaylists && !string.IsNullOrWhiteSpace(playlistType))
        {
            return RadioBrowserPlaybackPreflightResult.Block(
                "RadioBrowser points this station at an indirect playlist file that this speaker cannot play reliably. Try a different station.",
                reason: "indirect_playlist",
                resolvedUrl: streamUrl,
                playlistType: playlistType);
        }

        _logger.LogInformation(
            "RadioBrowser preflight allowed {StreamUrl} (hls={IsHls})",
            streamUrl,
            isHls);

        return RadioBrowserPlaybackPreflightResult.Allow(streamUrl);
    }

    public async Task<TuneInPlaybackPreflightResult> PreflightTuneInPlaybackAsync(string playbackHref, CancellationToken ct = default)
    {
        var guideId = ExtractTuneInGuideId(playbackHref);
        if (string.IsNullOrEmpty(guideId))
        {
            return TuneInPlaybackPreflightResult.Allow();
        }

        try
        {
            var probeUrl = string.Format(
                TuneInStreamBase,
                Uri.EscapeDataString(guideId),
                Uri.EscapeDataString(DefaultTuneInStreamFormats));

            using var request = CreateRequest(probeUrl);
            using var response = await _http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();

            var body = await response.Content.ReadAsStringAsync(ct);
            var candidates = ParseTuneInStreamCandidates(body);
            if (candidates.Count == 0)
            {
                return TuneInPlaybackPreflightResult.Block(
                    "TuneIn did not return a playable stream for this station.",
                    reason: "no_streams");
            }

            var candidate = candidates[0];
            _logger.LogInformation(
                "TuneIn preflight resolved {PlaybackHref} to {ResolvedUrl} (direct={IsDirect}, playlist={PlaylistType})",
                playbackHref,
                candidate.Url,
                candidate.IsDirect,
                candidate.PlaylistType);

            if (IsTuneInCompatibilityPlaceholder(candidate.Url))
            {
                return TuneInPlaybackPreflightResult.Block(
                    "TuneIn says this station is not compatible with the stream formats this speaker can play.",
                    reason: "not_compatible",
                    resolvedUrl: candidate.Url,
                    isDirect: candidate.IsDirect,
                    playlistType: candidate.PlaylistType);
            }

            if (!candidate.IsDirect || !string.IsNullOrWhiteSpace(candidate.PlaylistType))
            {
                return TuneInPlaybackPreflightResult.Block(
                    "TuneIn resolved this station to an indirect playlist stream that this speaker cannot play reliably yet. Try another station.",
                    reason: "indirect_playlist",
                    resolvedUrl: candidate.Url,
                    isDirect: candidate.IsDirect,
                    playlistType: candidate.PlaylistType);
            }

            return TuneInPlaybackPreflightResult.Allow(
                resolvedUrl: candidate.Url,
                isDirect: candidate.IsDirect,
                playlistType: candidate.PlaylistType);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException)
        {
            _logger.LogWarning(ex, "TuneIn playback preflight failed for {PlaybackHref}", playbackHref);
            return TuneInPlaybackPreflightResult.Block(
                "TuneIn could not verify this station right now. Try again in a moment.",
                reason: "preflight_failed");
        }
    }

    // ---- internals ----

    private async Task<BmxNavResponse> CreateTuneInNavigateResponseAsync(
        string? encodedUri,
        string tuneInUri,
        int? subsection,
        bool includeSearchLink,
        CancellationToken ct)
    {
        List<BmxSection> sections;
        if (IsOpmlTuneInUri(tuneInUri))
        {
            sections = await GetTuneInAshxSectionsAsync(tuneInUri, subsection, ct);
        }
        else
        {
            sections = await GetTuneInJsonApiSectionsAsync(tuneInUri, subsection, ct);
        }

        var href = "/v1/navigate";
        if (subsection is int subsectionValue)
        {
            href += $"/sub/{subsectionValue}";
        }
        if (!string.IsNullOrEmpty(encodedUri))
        {
            href += $"/{encodedUri}";
        }

        var response = new BmxNavResponse
        {
            Links = new BmxLinks
            {
                Self = new BmxLink { Href = href },
            },
            Sections = sections,
        };

        if (includeSearchLink)
        {
            response.Links.BmxSearch = new BmxLink
            {
                Href = "/v1/search?q={query}",
                Templated = true,
            };
        }

        return response;
    }

    private async Task<List<BmxSection>> GetTuneInAshxSectionsAsync(string tuneInUri, int? subsection, CancellationToken ct)
    {
        using var document = await GetJsonDocumentAsync(tuneInUri, ct);
        var sections = new List<BmxSection>();
        var topLevelItems = new List<BmxItem>();
        var body = GetArray(document.RootElement, "body");
        var index = 0;

        foreach (var item in body)
        {
            if (subsection is int subsectionValue && index != subsectionValue)
            {
                index++;
                continue;
            }

            var itemType = GetString(item, "type");
            switch (itemType)
            {
                case "link":
                    var children = GetArray(item, "children");
                    if (children.Count > 0)
                    {
                        var section = new BmxSection
                        {
                            Name = GetString(item, "text"),
                            Items = new List<BmxItem>(),
                        };

                        foreach (var child in children)
                        {
                            var childType = GetString(child, "type");
                            section.Items.Add(childType == "audio"
                                ? ParseTuneInNavigatePlayItem(child)
                                : ParseTuneInNavigateLink(child));
                        }

                        sections.Add(section);
                    }
                    else
                    {
                        topLevelItems.Add(ParseTuneInNavigateLink(item));
                    }
                    break;
                case "audio":
                    topLevelItems.Add(ParseTuneInNavigatePlayItem(item));
                    break;
            }

            index++;
        }

        if (topLevelItems.Count > 0)
        {
            sections.Insert(0, new BmxSection { Items = topLevelItems });
        }

        return sections;
    }

    private async Task<List<BmxSection>> GetTuneInJsonApiSectionsAsync(string tuneInUri, int? subsection, CancellationToken ct)
    {
        using var document = await GetJsonDocumentAsync(tuneInUri, ct);
        var sections = new List<BmxSection>();
        var body = GetArray(document.RootElement, "body");
        var index = 0;

        foreach (var item in body)
        {
            if (subsection is int subsectionValue && index != subsectionValue)
            {
                index++;
                continue;
            }

            sections.Add(ParseTuneInSearchSection(item, index, query: null));
            index++;
        }

        return sections;
    }

    private async Task<BmxNavResponse> TuneInNavigateProfileAsync(string encodedProfileUri, CancellationToken ct)
    {
        var decodedProfileUri = DecodeBase64Url(encodedProfileUri);
        using var document = await GetJsonDocumentAsync(decodedProfileUri, ct);

        var response = new BmxNavResponse
        {
            Links = new BmxLinks
            {
                Self = new BmxLink { Href = $"/v1/navigate/profiles/{encodedProfileUri}" },
            },
            Sections = new List<BmxSection>(),
        };

        foreach (var pivot in GetArray(document.RootElement, "pivots"))
        {
            if (!string.Equals(GetString(pivot, "text"), "contents", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var pivotUrl = GetString(pivot, "URL");
            if (string.IsNullOrEmpty(pivotUrl))
            {
                continue;
            }

            using var contentsDocument = await GetJsonDocumentAsync(pivotUrl, ct);
            var index = 0;
            foreach (var item in GetArray(contentsDocument.RootElement, "body"))
            {
                response.Sections.Add(ParseTuneInSearchSection(item, index, query: null));
                index++;
            }
        }

        return response;
    }

    private BmxSection ParseTuneInSearchSection(JsonElement item, int index, string? query)
    {
        var section = new BmxSection
        {
            Name = GetString(item, "Title", "text"),
            Items = new List<BmxItem>(),
        };

        if (!string.IsNullOrEmpty(query))
        {
            section.Links = new BmxLinks
            {
                Self = new BmxLink { Href = $"/v1/search/sub/{index}?q={Uri.EscapeDataString(query)}" },
            };
        }

        if (TryGetProperty(item, out var pivots, "Pivots") &&
            TryGetProperty(pivots, out var more, "More"))
        {
            var moreUrl = GetString(more, "Url");
            if (!string.IsNullOrEmpty(moreUrl) &&
                moreUrl.Contains("itemToken", StringComparison.Ordinal) &&
                Uri.TryCreate(moreUrl, UriKind.Absolute, out var moreUri) &&
                IsAllowedTuneInHost(moreUri))
            {
                section.Links ??= new BmxLinks();
                section.Links.BmxNext = new BmxLink
                {
                    Href = "/v1/search/next?cursor=" + EncodeBase64Url(moreUrl),
                };
            }
        }

        foreach (var child in GetArray(item, "Children", "children"))
        {
            var type = GetString(child, "Type", "className");
            switch (type)
            {
                case "Station":
                case "PlayItem":
                case "Topic":
                    section.Items.Add(ParseTuneInSearchPlayItem(child));
                    break;
                case "Program":
                case "Profile":
                    section.Items.Add(ParseTuneInSearchProfile(child));
                    break;
            }
        }

        return section;
    }

    private static BmxItem ParseTuneInNavigatePlayItem(JsonElement item) => new()
    {
        Name = GetString(item, "Title", "text"),
        ImageUrl = GetString(item, "image"),
        Subtitle = GetString(item, "subtext"),
        Links = new BmxLinks
        {
            BmxPlayback = new BmxLink
            {
                Href = $"/v1/playback/station/{GetString(item, "GuideId", "guide_id")}",
                Type = "stationurl",
            },
        },
    };

    private static BmxItem ParseTuneInNavigateLink(JsonElement item)
    {
        var href = GetString(item, "URL");
        return new BmxItem
        {
            Name = GetString(item, "Title", "text"),
            ImageUrl = GetString(item, "image"),
            Subtitle = GetString(item, "subtext"),
            Links = new BmxLinks
            {
                BmxNavigate = new BmxLink
                {
                    Href = "/v1/navigate/" + EncodeBase64Url(EnsureTuneInJsonUri(href)),
                },
            },
        };
    }

    private static BmxItem ParseTuneInSearchPlayItem(JsonElement item) => new()
    {
        Name = GetString(item, "Title", "text"),
        ImageUrl = GetString(item, "Image", "image"),
        Subtitle = GetString(item, "Subtitle", "subtext"),
        Links = new BmxLinks
        {
            BmxPlayback = new BmxLink
            {
                Href = $"/v1/playback/station/{GetString(item, "GuideId", "guide_id")}",
                Type = "stationurl",
            },
        },
    };

    private static BmxItem ParseTuneInSearchProfile(JsonElement item)
    {
        var profileName = GetString(item, "Title", "text");
        var image = GetString(item, "Image", "image");
        var subtitle = GetString(item, "Subtitle", "subtext");
        var href = string.Empty;

        if (TryGetProperty(item, out var actions, "Actions") &&
            TryGetProperty(actions, out var profile, "Profile"))
        {
            href = GetString(profile, "Url");
        }

        if (string.IsNullOrEmpty(href))
        {
            href = GetString(item, "URL");
        }

        var navigateLink = new BmxLink
        {
            Href = "/v1/navigate/profiles/" + EncodeBase64Url(href),
        };

        if (string.Equals(GetString(item, "Type"), "Program", StringComparison.Ordinal))
        {
            var guideId = GetString(item, "GuideId");
            if (!string.IsNullOrEmpty(guideId))
            {
                return new BmxItem
                {
                    Name = profileName,
                    ImageUrl = image,
                    Subtitle = subtitle,
                    Links = new BmxLinks
                    {
                        BmxPlayback = new BmxLink
                        {
                            Href = $"/v1/playback/episodes/{guideId}?encoded_name={EncodeBase64UrlPadded(profileName)}",
                            Type = "tracklisturl",
                        },
                        BmxNavigate = navigateLink,
                    },
                };
            }
        }

        return new BmxItem
        {
            Name = profileName,
            ImageUrl = image,
            Subtitle = subtitle,
            Links = new BmxLinks
            {
                BmxNavigate = navigateLink,
            },
        };
    }

    private async Task<T> GetJsonAsync<T>(string url, CancellationToken ct)
    {
        using var req = CreateRequest(url);
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        var value = await resp.Content.ReadFromJsonAsync<T>(JsonOpts, ct)
                    ?? throw new InvalidOperationException($"Empty JSON response from {url}");
        return value;
    }

    private async Task<JsonDocument> GetJsonDocumentAsync(string url, CancellationToken ct)
    {
        var normalizedUrl = EnsureTuneInJsonUri(url);
        _logger.LogDebug("Fetching browse JSON from {BrowseUrl}", normalizedUrl);
        using var req = CreateRequest(normalizedUrl);
        using var resp = await _http.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private static HttpRequestMessage CreateRequest(string url)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd("AfterTouch-MAUI/1.0");
        return req;
    }

    private static bool TryGetProperty(JsonElement element, out JsonElement value, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value))
            {
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string GetString(JsonElement element, params string[] names)
    {
        if (TryGetProperty(element, out var value, names) && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() ?? string.Empty;
        }

        return string.Empty;
    }

    private static List<JsonElement> GetArray(JsonElement element, params string[] names)
    {
        if (TryGetProperty(element, out var value, names) && value.ValueKind == JsonValueKind.Array)
        {
            var items = new List<JsonElement>();
            foreach (var item in value.EnumerateArray())
            {
                items.Add(item);
            }

            return items;
        }

        return [];
    }

    private static List<TuneInStreamCandidate> ParseTuneInStreamCandidates(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var payload = GetArray(document.RootElement, "body");
            if (payload.Count > 0)
            {
                var candidates = new List<TuneInStreamCandidate>(payload.Count);
                foreach (var item in payload)
                {
                    var url = GetString(item, "url");
                    if (string.IsNullOrWhiteSpace(url))
                    {
                        continue;
                    }

                    candidates.Add(new TuneInStreamCandidate(
                        Url: url,
                        IsDirect: GetBool(item, "is_direct"),
                        PlaylistType: GetString(item, "playlist_type")));
                }

                if (candidates.Count > 0)
                {
                    return candidates;
                }
            }
        }
        catch (JsonException)
        {
            // TuneIn sometimes returns plain-text bodies rather than JSON.
        }

        var lines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var plainCandidates = new List<TuneInStreamCandidate>(lines.Length);
        foreach (var line in lines)
        {
            if (line.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            plainCandidates.Add(new TuneInStreamCandidate(
                Url: line,
                IsDirect: false,
                PlaylistType: GuessPlaylistType(line)));
        }

        return plainCandidates;
    }

    private static bool GetBool(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(value.GetString(), out var parsed) && parsed,
            _ => false,
        };
    }

    private static string EnsureTuneInJsonUri(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return url;
        }

        if (!IsAllowedTuneInHost(uri))
        {
            return url;
        }

        var builder = new UriBuilder(uri)
        {
            Scheme = Uri.UriSchemeHttps,
            Port = -1,
        };

        var parts = new List<string>();
        var renderSet = false;
        foreach (var part in builder.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            var key = separator >= 0 ? part[..separator] : part;
            if (string.Equals(Uri.UnescapeDataString(key), "render", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add("render=json");
                renderSet = true;
            }
            else
            {
                parts.Add(part);
            }
        }

        if (!renderSet)
        {
            parts.Add("render=json");
        }

        builder.Query = string.Join("&", parts);

        return builder.Uri.ToString();
    }

    private static bool IsOpmlTuneInUri(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && string.Equals(uri.Host, "opml.radiotime.com", StringComparison.OrdinalIgnoreCase);

    private static bool IsAllowedTuneInHost(Uri uri) =>
        string.Equals(uri.Host, "opml.radiotime.com", StringComparison.OrdinalIgnoreCase)
        || string.Equals(uri.Host, "api.radiotime.com", StringComparison.OrdinalIgnoreCase);

    private static string DecodeBase64Url(string encoded)
    {
        var normalized = encoded.Replace('-', '+').Replace('_', '/');
        normalized = normalized.PadRight(normalized.Length + ((4 - normalized.Length % 4) % 4), '=');
        return Encoding.UTF8.GetString(Convert.FromBase64String(normalized));
    }

    private static string EncodeBase64Url(string raw)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string EncodeBase64UrlPadded(string raw)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw))
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string? ExtractTuneInGuideId(string playbackHref)
    {
        if (string.IsNullOrWhiteSpace(playbackHref))
        {
            return null;
        }

        var path = playbackHref.Split('?', 2)[0];
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 0 ? null : segments[^1];
    }

    private static bool IsTuneInCompatibilityPlaceholder(string url) =>
        url.Contains("notcompatible.", StringComparison.OrdinalIgnoreCase);

    private static string? GuessPlaylistType(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var path = uri.AbsolutePath;
        if (path.EndsWith(".pls", StringComparison.OrdinalIgnoreCase))
        {
            return "pls";
        }

        if (path.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase))
        {
            return "m3u";
        }

        if (path.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
        {
            return "m3u8";
        }

        return null;
    }
}

public sealed record TuneInPlaybackPreflightResult(
    bool IsPlayable,
    string? FailureMessage,
    string Reason,
    string? ResolvedUrl = null,
    bool IsDirect = false,
    string? PlaylistType = null)
{
    public static TuneInPlaybackPreflightResult Allow(
        string? resolvedUrl = null,
        bool isDirect = false,
        string? playlistType = null) =>
        new(
            IsPlayable: true,
            FailureMessage: null,
            Reason: "allowed",
            ResolvedUrl: resolvedUrl,
            IsDirect: isDirect,
            PlaylistType: playlistType);

    public static TuneInPlaybackPreflightResult Block(
        string failureMessage,
        string reason,
        string? resolvedUrl = null,
        bool isDirect = false,
        string? playlistType = null) =>
        new(
            IsPlayable: false,
            FailureMessage: failureMessage,
            Reason: reason,
            ResolvedUrl: resolvedUrl,
            IsDirect: isDirect,
            PlaylistType: playlistType);
}

internal sealed record TuneInStreamCandidate(string Url, bool IsDirect, string? PlaylistType);

public sealed record RadioBrowserPlaybackPreflightResult(
    bool IsPlayable,
    string? FailureMessage,
    string Reason,
    string? ResolvedUrl = null,
    string? PlaylistType = null)
{
    public static RadioBrowserPlaybackPreflightResult Allow(string? resolvedUrl = null) =>
        new(
            IsPlayable: true,
            FailureMessage: null,
            Reason: "allowed",
            ResolvedUrl: resolvedUrl);

    public static RadioBrowserPlaybackPreflightResult Block(
        string failureMessage,
        string reason,
        string? resolvedUrl = null,
        string? playlistType = null) =>
        new(
            IsPlayable: false,
            FailureMessage: failureMessage,
            Reason: reason,
            ResolvedUrl: resolvedUrl,
            PlaylistType: playlistType);
}
