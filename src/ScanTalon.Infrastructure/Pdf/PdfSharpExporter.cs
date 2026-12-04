using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace ScanTalon.Infrastructure.Pdf;

/// <summary>
/// One PDF page per scanned image, sized to the physical size of the scan.
/// JPEGs are embedded as they are (no re-compression), so quality and file size are kept.
/// </summary>
internal sealed class PdfSharpExporter : IPdfExporter
{
    public Task ExportAsync(IReadOnlyList<ScannedPage> pages, string path, CancellationToken cancellationToken) =>
        Task.Run(() => Export(pages, path, cancellationToken), cancellationToken);

    private static void Export(IReadOnlyList<ScannedPage> pages, string path, CancellationToken cancellationToken)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = Path.GetFileNameWithoutExtension(path);
        pdf.Info.Creator = "ScanTalon";

        foreach (var scanned in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var image = XImage.FromFile(scanned.ImagePath);

            // Size from the resolution we scanned at, not from metadata inside the JPEG.
            var width = image.PixelWidth * 72.0 / scanned.Resolution;
            var height = image.PixelHeight * 72.0 / scanned.Resolution;
            var sideways = scanned.Rotation is 90 or 270;

            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(sideways ? height : width);
            page.Height = XUnit.FromPoint(sideways ? width : height);

            using var gfx = XGraphics.FromPdfPage(page);
            gfx.TranslateTransform(page.Width.Point / 2, page.Height.Point / 2);
            gfx.RotateTransform(scanned.Rotation);
            gfx.DrawImage(image, -width / 2, -height / 2, width, height);
        }

        // Write next to the target first so a failure never leaves a half-written PDF behind.
        var temp = path + ".tmp";
        pdf.Save(temp);
        File.Move(temp, path, overwrite: true);
    }
}
