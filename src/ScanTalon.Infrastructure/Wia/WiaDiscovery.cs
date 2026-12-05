using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Scanning;
using Microsoft.Extensions.Logging;
using Windows.Devices.Enumeration;
using Windows.Devices.Scanners;

namespace ScanTalon.Infrastructure.Wia;

/// <summary>
/// Lists the scanners installed in Windows (WIA devices): USB scanners, and network scanners that were
/// added under Settings → Bluetooth &amp; devices → Printers &amp; scanners.
/// </summary>
/// <remarks>
/// A network scanner that is both installed in Windows and found over eSCL appears twice, once per way of
/// reaching it. The names come from different sources (the driver and the scanner's own announcement)
/// and rarely match exactly, so they are not merged; the scanner list shows how each one is reached.
/// </remarks>
internal sealed class WiaDiscovery(ILogger<WiaDiscovery> logger) : IScannerDiscovery
{
    /// <summary>Asks Windows for its enabled scanners. Fast: no network search is involved.</summary>
    /// <param name="timeout">Not used; Windows answers from its device list.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The installed scanners; empty when there are none or the query failed (logged).</returns>
    public async Task<IReadOnlyList<ScannerInfo>> DiscoverAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            var devices = await DeviceInformation.FindAllAsync(ImageScanner.GetDeviceSelector()).AsTask(cancellationToken);
            return devices
                .Where(d => d.IsEnabled)
                .Select(d => new ScannerInfo(d.Name, WiaAddress.Build(d.Id)))
                .ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Listing the scanners installed in Windows failed");
            return [];
        }
    }
}
