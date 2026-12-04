using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Scanning;
using Microsoft.Extensions.Logging;
using Zeroconf;

namespace ScanTalon.Infrastructure.Escl;

/// <summary>
/// Finds eSCL scanners on the local network by asking for the <c>_uscan._tcp</c> mDNS (Bonjour) service,
/// the service type that AirScan and Mopria scanners advertise.
/// </summary>
/// <remarks>
/// Only <c>_uscan</c> (eSCL over plain HTTP) is searched for, not <c>_uscans</c> (HTTPS); the client talks
/// plain HTTP to the scanner on the local network.
/// </remarks>
internal sealed class EsclDiscovery(ILogger<EsclDiscovery> logger) : IScannerDiscovery
{
    /// <summary>The DNS-SD service type of eSCL over HTTP, fully qualified as Zeroconf expects it.</summary>
    private const string Service = "_uscan._tcp.local.";

    /// <summary>
    /// Sends an mDNS query and turns every answering scanner into a <see cref="ScannerInfo"/> with its
    /// eSCL base address (IP address, port and the resource path from the TXT record).
    /// </summary>
    /// <param name="timeout">How long to listen for answers per query.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>
    /// The scanners found, one per base address; an empty list when none answered or the search failed
    /// (a failure is logged, not thrown, because the user can still type the address).
    /// </returns>
    /// <exception cref="OperationCanceledException">The search was cancelled.</exception>
    public async Task<IReadOnlyList<ScannerInfo>> DiscoverAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            // mDNS runs over UDP multicast and the first query is often lost (the test scanner answered
            // only on a retry), so ask more than once before concluding there is no scanner.
            var hosts = await ZeroconfResolver.ResolveAsync(Service, timeout, retries: 2, retryDelayMilliseconds: 500, cancellationToken: cancellationToken);
            var scanners = new List<ScannerInfo>();
            foreach (var host in hosts)
            {
                // Zeroconf keys the services by full instance name, not by service type,
                // e.g. "Example MFP 1000 Series [1A2B3C]._uscan._tcp.local.", so match the suffix.
                var service = host.Services
                    .FirstOrDefault(s => s.Key.EndsWith(Service, StringComparison.OrdinalIgnoreCase)).Value;
                if (service is null) continue;

                // TXT record keys from the Mopria/AirScan spec: "rs" is the resource path (normally "eSCL"),
                // "ty" the human-readable make and model. Both are optional, hence the fallbacks.
                var properties = service.Properties.SelectMany(p => p).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
                // An empty value counts as missing; an empty "rs" would give the URI a double slash.
                var resourcePath = NonEmpty(properties.GetValueOrDefault("rs")) ?? "eSCL";
                var name = NonEmpty(properties.GetValueOrDefault("ty")) ?? host.DisplayName;
                var uri = ScannerAddress.Build(host.IPAddress, service.Port, resourcePath);
                scanners.Add(new ScannerInfo(name, uri));
            }
            // A scanner may answer on several interfaces or in several retries.
            return scanners.DistinctBy(s => s.BaseUri).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "mDNS search for scanners failed");
            return [];
        }
    }

    /// <summary>The value, or null when it is missing or only whitespace.</summary>
    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

/// <summary>
/// Builds and parses eSCL base addresses: the absolute URI, ending in a slash, that the eSCL resources
/// (<c>ScannerCapabilities</c>, <c>ScannerStatus</c>, <c>ScanJobs</c>) are resolved against.
/// </summary>
public static class ScannerAddress
{
    /// <summary>
    /// Turns what the user typed ("192.168.1.119", "printer.local", "http://host:8080/eSCL") into the eSCL base address.
    /// </summary>
    /// <param name="text">The address as typed; a missing scheme means HTTP and a missing path means <c>/eSCL/</c>.</param>
    /// <param name="uri">The base address when the text could be parsed; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is an HTTP or HTTPS address.</returns>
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

    /// <summary>Builds the base address <c>{scheme}://{host}:{port}/{resourcePath}/</c>.</summary>
    /// <param name="host">Host name or IP address.</param>
    /// <param name="port">TCP port; the scheme's default port is left out of the URI.</param>
    /// <param name="resourcePath">The eSCL resource path, with or without slashes (normally "eSCL").</param>
    /// <param name="scheme">"http" or "https".</param>
    /// <returns>The base address. It always ends in a slash, so relative resource names resolve below it.</returns>
    public static Uri Build(string host, int port, string resourcePath, string scheme = "http")
    {
        // The trailing slash matters: new Uri(base, "ScanJobs") would otherwise replace the last segment.
        var builder = new UriBuilder(scheme, host, port, "/" + resourcePath.Trim('/') + "/");
        // Leave the default port out so the address looks like what the user typed and compares equal.
        if ((scheme == "http" && port == 80) || (scheme == "https" && port == 443)) builder.Port = -1;
        return builder.Uri;
    }
}
