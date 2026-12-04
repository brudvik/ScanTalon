using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Scanning;
using MediatR;

namespace ScanTalon.Application.Scanning.Queries;

/// <summary>Finds eSCL scanners on the local network (mDNS).</summary>
public sealed record DiscoverScannersQuery(TimeSpan Timeout) : IRequest<IReadOnlyList<ScannerInfo>>;

public sealed record GetScannerCapabilitiesQuery(Uri Scanner) : IRequest<ScannerCapabilities>;

public sealed record GetScannerStatusQuery(Uri Scanner) : IRequest<ScannerStatus>;

internal sealed class ScannerQueryHandlers(IScannerDiscovery discovery, IScannerClient scanner) :
    IRequestHandler<DiscoverScannersQuery, IReadOnlyList<ScannerInfo>>,
    IRequestHandler<GetScannerCapabilitiesQuery, ScannerCapabilities>,
    IRequestHandler<GetScannerStatusQuery, ScannerStatus>
{
    public Task<IReadOnlyList<ScannerInfo>> Handle(DiscoverScannersQuery request, CancellationToken cancellationToken) =>
        discovery.DiscoverAsync(request.Timeout, cancellationToken);

    public Task<ScannerCapabilities> Handle(GetScannerCapabilitiesQuery request, CancellationToken cancellationToken) =>
        scanner.GetCapabilitiesAsync(request.Scanner, cancellationToken);

    public Task<ScannerStatus> Handle(GetScannerStatusQuery request, CancellationToken cancellationToken) =>
        scanner.GetStatusAsync(request.Scanner, cancellationToken);
}
