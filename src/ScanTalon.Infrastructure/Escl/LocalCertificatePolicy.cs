using System.Net;
using System.Net.Security;
using System.Net.Sockets;

namespace ScanTalon.Infrastructure.Escl;

/// <summary>
/// Decides which HTTPS certificates the eSCL client accepts: every valid certificate, and the
/// self-signed ones that network scanners come with, but only from scanners on the local network.
/// </summary>
/// <remarks>
/// <para>
/// Scanners that offer eSCL over HTTPS (<c>_uscans</c>) almost always present a certificate they made
/// themselves: no public authority can vouch for "192.168.1.20" or "printer.local". Rejecting those
/// would make HTTPS scanners unusable, while the connection is still encrypted, which is better than
/// plain HTTP.
/// </para>
/// <para>
/// The exception is limited to hosts that can only be on the local network: private and link-local
/// IP addresses, loopback, single-label names such as "printer", and names under the local-only
/// endings in <see cref="LocalSuffixes"/> (such as <c>.local</c> and <c>.home.arpa</c>).
/// A public address or domain must present a valid certificate as usual.
/// </para>
/// </remarks>
internal static class LocalCertificatePolicy
{
    /// <summary>
    /// The certificate check for the eSCL <see cref="HttpClientHandler"/>.
    /// </summary>
    /// <param name="requestUri">The address being called.</param>
    /// <param name="errors">What the normal certificate check found wrong, if anything.</param>
    /// <returns>True to continue with the connection.</returns>
    public static bool Accept(Uri? requestUri, SslPolicyErrors errors) =>
        errors == SslPolicyErrors.None || (requestUri is not null && IsLocal(requestUri.IdnHost));

    /// <summary>True when <paramref name="host"/> can only be a device on the local network.</summary>
    /// <param name="host">A host name or IP address, without brackets.</param>
    public static bool IsLocal(string host)
    {
        if (IPAddress.TryParse(host.Trim('[', ']'), out var address)) return IsLocal(address);

        var name = host.TrimEnd('.');
        // "printer" (no dot) can only be resolved on the local network; the suffixes are reserved or
        // conventional for home and office networks and never resolve on the internet.
        return (name.Length > 0 && !name.Contains('.'))
               || LocalSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Name endings that only exist on a local network: <c>.local</c> (mDNS), <c>.home.arpa</c> (RFC 8375),
    /// <c>.internal</c> (reserved for private use), and <c>.lan</c> / <c>.home</c> / <c>.localdomain</c>, which
    /// home routers hand out.
    /// </summary>
    private static readonly string[] LocalSuffixes = [".local", ".home.arpa", ".internal", ".lan", ".home", ".localdomain"];

    /// <summary>Loopback, private (RFC 1918), link-local and unique-local IPv6 addresses.</summary>
    private static bool IsLocal(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return true;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 10
                   || (b[0] == 172 && b[1] is >= 16 and <= 31)
                   || (b[0] == 192 && b[1] == 168)
                   || (b[0] == 169 && b[1] == 254); // link-local: a scanner without a DHCP server
        }

        return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal;
    }
}
