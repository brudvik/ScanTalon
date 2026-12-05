using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;
using ScanTalon.Infrastructure.Wia;

namespace ScanTalon.Infrastructure;

/// <summary>
/// The <see cref="IScannerClient"/> the application uses: sends each call to the eSCL client or the
/// Windows (WIA) client, depending on the scanner's address.
/// </summary>
/// <remarks>
/// A scanner is identified by one URI (see <see cref="ScannerInfo.BaseUri"/>): <c>http(s)://…</c> for
/// a network scanner reached over eSCL, <c>wia://…</c> for one installed in Windows
/// (see <see cref="WiaAddress"/>). The application layer never needs to know which kind it has.
/// </remarks>
internal sealed class ScannerClientRouter(EsclScannerClient escl, WiaScannerClient wia) : IScannerClient
{
    /// <inheritdoc />
    public Task<ScannerCapabilities> GetCapabilitiesAsync(Uri scanner, CancellationToken cancellationToken) =>
        For(scanner).GetCapabilitiesAsync(scanner, cancellationToken);

    /// <inheritdoc />
    public Task<ScannerStatus> GetStatusAsync(Uri scanner, CancellationToken cancellationToken) =>
        For(scanner).GetStatusAsync(scanner, cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<byte[]> ScanAsync(Uri scanner, ScanSettings settings, CancellationToken cancellationToken) =>
        For(scanner).ScanAsync(scanner, settings, cancellationToken);

    private IScannerClient For(Uri scanner) => WiaAddress.IsWia(scanner) ? wia : escl;
}

/// <summary>
/// The <see cref="IScannerDiscovery"/> the application uses: searches the network (eSCL over mDNS) and
/// lists the scanners installed in Windows (WIA) at the same time, network scanners first.
/// </summary>
internal sealed class CombinedScannerDiscovery(EsclDiscovery network, WiaDiscovery windows) : IScannerDiscovery
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ScannerInfo>> DiscoverAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        // Both run at once: the network search waits for answers, the Windows list is ready at once.
        var found = await Task.WhenAll(
            network.DiscoverAsync(timeout, cancellationToken),
            windows.DiscoverAsync(timeout, cancellationToken));
        return [.. found[0], .. found[1]];
    }
}
