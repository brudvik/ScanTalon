using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Scanning;
using Microsoft.Extensions.Logging;
using Zeroconf;

namespace ScanTalon.Infrastructure.Escl;

/// <summary>Finds eSCL scanners by asking for the _uscan._tcp mDNS service (what AirScan and Mopria use).</summary>
internal sealed class EsclDiscovery(ILogger<EsclDiscovery> logger) : IScannerDiscovery
{
    private const string Service = "_uscan._tcp.local.";

    public async Task<IReadOnlyList<ScannerInfo>> DiscoverAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            // The first query is often lost (the test scanner answered only on a retry), so ask more than once.
            var hosts = await ZeroconfResolver.ResolveAsync(Service, timeout, retries: 2, retryDelayMilliseconds: 500, cancellationToken: cancellationToken);
            var scanners = new List<ScannerInfo>();
            foreach (var host in hosts)
            {
                // Keys are full instance names, e.g. "Example MFP 1000 Series [1A2B3C]._uscan._tcp.local."
                var service = host.Services
                    .FirstOrDefault(s => s.Key.EndsWith(Service, StringComparison.OrdinalIgnoreCase)).Value;
                if (service is null) continue;

                var properties = service.Properties.SelectMany(p => p).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
                var resourcePath = properties.GetValueOrDefault("rs") ?? "eSCL";
                var name = properties.GetValueOrDefault("ty") ?? host.DisplayName;
                var uri = ScannerAddress.Build(host.IPAddress, service.Port, resourcePath);
                scanners.Add(new ScannerInfo(name, uri));
            }
            return scanners.DistinctBy(s => s.BaseUri).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "mDNS-søk etter skannere feilet");
            return [];
        }
    }
}

public static class ScannerAddress
{
    /// <summary>
    /// Turns what the user typed ("192.168.1.119", "skriver.local", "http://host:8080/eSCL") into the eSCL base address.
    /// </summary>
    public static bool TryParse(string? text, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (!text.Contains("://", StringComparison.Ordinal)) text = "http://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https")) return false;

        var path = parsed.AbsolutePath.Trim('/');
        uri = Build(parsed.Host, parsed.Port, path.Length == 0 ? "eSCL" : path, parsed.Scheme);
        return true;
    }

    public static Uri Build(string host, int port, string resourcePath, string scheme = "http")
    {
        var builder = new UriBuilder(scheme, host, port, "/" + resourcePath.Trim('/') + "/");
        if ((scheme == "http" && port == 80) || (scheme == "https" && port == 443)) builder.Port = -1;
        return builder.Uri;
    }
}
