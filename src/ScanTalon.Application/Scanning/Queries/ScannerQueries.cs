using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Scanning;
using MediatR;

namespace ScanTalon.Application.Scanning.Queries;

/// <summary>Finds eSCL scanners on the local network (mDNS).</summary>
/// <param name="Timeout">How long to listen for answers; scanners on Wi-Fi may need a few seconds.</param>
public sealed record DiscoverScannersQuery(TimeSpan Timeout) : IRequest<IReadOnlyList<ScannerInfo>>;

/// <summary>Reads what a scanner can do: sources, sizes, resolutions and colour modes.</summary>
/// <param name="Scanner">The scanner's eSCL root.</param>
public sealed record GetScannerCapabilitiesQuery(Uri Scanner) : IRequest<ScannerCapabilities>;

/// <summary>Reads a scanner's current state and whether its feeder has paper; polled by the UI.</summary>
/// <param name="Scanner">The scanner's eSCL root.</param>
public sealed record GetScannerStatusQuery(Uri Scanner) : IRequest<ScannerStatus>;

/// <summary>Handles the scanner queries by passing them straight on to the infrastructure.</summary>
internal sealed class ScannerQueryHandlers(IScannerDiscovery discovery, IScannerClient scanner) :
    IRequestHandler<DiscoverScannersQuery, IReadOnlyList<ScannerInfo>>,
    IRequestHandler<GetScannerCapabilitiesQuery, ScannerCapabilities>,
    IRequestHandler<GetScannerStatusQuery, ScannerStatus>
{
    /// <summary>Searches the network for scanners.</summary>
    /// <param name="request">The listening time.</param>
    /// <param name="cancellationToken">Stops the search early.</param>
    /// <returns>The scanners found; empty when none answered.</returns>
    public Task<IReadOnlyList<ScannerInfo>> Handle(DiscoverScannersQuery request, CancellationToken cancellationToken) =>
        discovery.DiscoverAsync(request.Timeout, cancellationToken);

    /// <summary>Reads the scanner's capabilities.</summary>
    /// <param name="request">The scanner.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The capabilities.</returns>
    /// <exception cref="ScanTalon.Domain.DomainException">The scanner cannot be reached.</exception>
    public Task<ScannerCapabilities> Handle(GetScannerCapabilitiesQuery request, CancellationToken cancellationToken) =>
        scanner.GetCapabilitiesAsync(request.Scanner, cancellationToken);

    /// <summary>Reads the scanner's status.</summary>
    /// <param name="request">The scanner.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The status.</returns>
    /// <exception cref="ScanTalon.Domain.DomainException">The scanner cannot be reached.</exception>
    public Task<ScannerStatus> Handle(GetScannerStatusQuery request, CancellationToken cancellationToken) =>
        scanner.GetStatusAsync(request.Scanner, cancellationToken);
}
