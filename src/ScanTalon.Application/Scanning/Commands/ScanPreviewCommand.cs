using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using MediatR;

namespace ScanTalon.Application.Scanning.Commands;

/// <summary>Scans the whole glass at low resolution so the user can choose an area. Not added to the document.</summary>
public sealed record ScanPreviewCommand(Uri Scanner) : IRequest<PreviewResult>;

/// <param name="Image">JPEG of the whole glass.</param>
/// <param name="Area">The scanned area in 1/300 inch; the image covers exactly this.</param>
public sealed record PreviewResult(byte[] Image, ScanRegion Area);

internal sealed class ScanPreviewHandler(IScannerClient scanner) : IRequestHandler<ScanPreviewCommand, PreviewResult>
{
    public async Task<PreviewResult> Handle(ScanPreviewCommand request, CancellationToken cancellationToken)
    {
        var capabilities = await scanner.GetCapabilitiesAsync(request.Scanner, cancellationToken);
        var platen = capabilities.Platen ?? throw new DomainException("Skanneren har ingen glassplate.");

        await scanner.EnsureReadyAsync(request.Scanner, ScanSource.Platen, cancellationToken);

        var area = platen.FullArea;
        var resolution = platen.Resolutions.Where(r => r >= 75).DefaultIfEmpty(platen.Resolutions.Min()).Min();
        var settings = new ScanSettings(ScanSource.Platen, ColorMode.Color, resolution, ScanIntent.Preview, area);

        await foreach (var image in scanner.ScanAsync(request.Scanner, settings, cancellationToken))
        {
            return new PreviewResult(image, area);
        }
        throw new DomainException("Skanneren leverte ikke noe bilde.");
    }
}
