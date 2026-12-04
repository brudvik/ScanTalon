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
            return new PreviewResult(image, ActualArea(image, area, resolution));
        }
        throw new DomainException("Skanneren leverte ikke noe bilde.");
    }

    /// <summary>
    /// The area the image really covers. Scanners may deliver less than asked for (a glass shorter than
    /// the reported maximum); a marked area must then be mapped onto what was scanned, not what was asked.
    /// </summary>
    internal static ScanRegion ActualArea(byte[] image, ScanRegion requested, int resolution)
    {
        if (!JpegSize.TryRead(image, out var width, out var height)) return requested;
        var scale = (double)ScanRegion.UnitsPerInch / resolution;
        return requested with
        {
            Width = Math.Min(requested.Width, (int)Math.Round(width * scale)),
            Height = Math.Min(requested.Height, (int)Math.Round(height * scale))
        };
    }
}
