namespace SoundTouchMaui.Services;

public static class ArtworkUrlNormalizer
{
    public static string Normalize(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return url;

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
            return url;

        if (!IsTuneInOrRadioTimeHost(uri.Host))
            return url;

        var builder = new UriBuilder(uri)
        {
            Scheme = Uri.UriSchemeHttps,
            Port = -1,
        };

        return builder.Uri.AbsoluteUri;
    }

    private static bool IsTuneInOrRadioTimeHost(string host)
        => string.Equals(host, "tunein.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".tunein.com", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "radiotime.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".radiotime.com", StringComparison.OrdinalIgnoreCase);
}
