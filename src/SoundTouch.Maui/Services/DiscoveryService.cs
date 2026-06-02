using Microsoft.Extensions.Logging;
using Zeroconf;

namespace SoundTouchMaui.Services;

public record DiscoveredDevice(string Name, string Host, int Port);

// Scans the local network for SoundTouch speakers via mDNS. Bose advertises
// `_soundtouch._tcp.local.` (classic speakers — ST10/20/30) and
// `_soundtouchstick._tcp.local.` (the wireless adapter). The control API
// is always on port 8090 regardless of what mDNS advertises; we use the
// SRV record only for the IP.
public class DiscoveryService
{
    private static readonly string[] ServiceTypes =
    {
        "_soundtouch._tcp.local.",
        "_soundtouchstick._tcp.local.",
    };

    private const int ControlPort = 8090;

    private readonly ILogger<DiscoveryService> _logger;

    public DiscoveryService(ILogger<DiscoveryService> logger)
    {
        _logger = logger;
    }

    public async Task<IReadOnlyList<DiscoveredDevice>> ScanAsync(
        TimeSpan? timeout = null,
        CancellationToken ct = default
    )
    {
        var scanTime = timeout ?? TimeSpan.FromSeconds(4);

        try
        {
            var responses = await ZeroconfResolver.ResolveAsync(
                ServiceTypes,
                scanTime: scanTime,
                cancellationToken: ct
            );

            var byHost = new Dictionary<string, DiscoveredDevice>(StringComparer.OrdinalIgnoreCase);

            foreach (var host in responses)
            {
                // Prefer the speaker's friendly display name (mDNS instance
                // name strips the service-type suffix automatically).
                var name = string.IsNullOrWhiteSpace(host.DisplayName)
                    ? host.IPAddress
                    : host.DisplayName;
                var ip = host.IPAddress;
                if (string.IsNullOrEmpty(ip))
                    continue;
                byHost[ip] = new DiscoveredDevice(name, ip, ControlPort);
            }

            return byHost.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "mDNS scan failed.");
            return Array.Empty<DiscoveredDevice>();
        }
    }
}
