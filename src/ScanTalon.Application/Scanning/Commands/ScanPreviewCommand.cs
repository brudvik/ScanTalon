using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using MediatR;

namespace ScanTalon.Application.Scanning.Commands;

/// <summary>Scans the whole glass at low resolution so the user can choose an area. Not added to the document.</summary>
/// <param name="Scanner">The scanner's eSCL root.</param>
public sealed record ScanPreviewCommand(Uri Scanner) : IRequest<PreviewResult>;

/// <summary>The preview image and the area it shows.</summary>
/// <param name="Image">JPEG of the whole glass.</param>
/// <param name="Area">The scanned area in 1/300 inch; the image covers exactly this.</param>
public sealed record PreviewResult(byte[] Image, ScanRegion Area);

/// <summary>Handles <see cref="ScanPreviewCommand"/>.</summary>
internal sealed class ScanPreviewHandler(IScannerClient scanner) : IRequestHandler<ScanPreviewCommand, PreviewResult>
{
    /// <summary>Runs a platen job over the full glass at the lowest resolution of at least 75 dpi and returns its single image.</summary>
    /// <param name="request">The scanner.</param>
    /// <param name="cancellationToken">Cancels the preview; the job is cancelled on the scanner.</param>
    /// <returns>The image and the area it really covers.</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.NoPlaten"/> when the scanner has no glass, <see cref="ErrorCode.NoImageReceived"/>
    /// when the job ends without an image, or any error from the readiness check and the scan itself.
    /// </exception>
    public async Task<PreviewResult> Handle(ScanPreviewCommand request, CancellationToken cancellationToken)
    {
        var capabilities = await scanner.GetCapabilitiesAsync(request.Scanner, cancellationToken);
        var platen = capabilities.Platen ?? throw new DomainException(ErrorCode.NoPlaten);

        await scanner.EnsureReadyAsync(request.Scanner, ScanSource.Platen, cancellationToken);

        var area = platen.FullArea;
        // The lowest supported resolution from 75 dpi up: enough to mark an area on screen and fast to
        // scan. Below 75 the preview gets too coarse; if the scanner offers nothing that high, take its
        // lowest, and if it lists no resolutions at all, ask for 75 (every eSCL scanner supports it).
        var lowest = platen.Resolutions.DefaultIfEmpty(75).Min();
        var resolution = platen.Resolutions.Where(r => r >= 75).DefaultIfEmpty(lowest).Min();
        var settings = new ScanSettings(ScanSource.Platen, ColorMode.Color, resolution, ScanIntent.Preview, area);

        // A platen job delivers one image. Returning from inside the loop disposes the enumerator,
        // which closes the job on the scanner; some scanners would otherwise keep it "Processing".
        await foreach (var image in scanner.ScanAsync(request.Scanner, settings, cancellationToken))
        {
            return new PreviewResult(image, ActualArea(image, area, resolution));
        }
        throw new DomainException(ErrorCode.NoImageReceived);
    }

    /// <summary>
    /// The area the image really covers. Scanners may deliver less than asked for (a glass shorter than
    /// the reported maximum); a marked area must then be mapped onto what was scanned, not what was asked.
    /// </summary>
    /// <param name="image">The preview JPEG.</param>
    /// <param name="requested">The area that was asked for.</param>
    /// <param name="resolution">The resolution the image was scanned at, to convert pixels to 1/300 inch.</param>
    /// <returns>
    /// <paramref name="requested"/>, shrunk to the image's size; never larger than requested. The
    /// requested area unchanged when the JPEG header cannot be read.
    /// </returns>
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
