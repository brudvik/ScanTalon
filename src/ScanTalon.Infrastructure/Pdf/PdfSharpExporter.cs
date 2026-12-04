using ScanTalon.Application.Abstractions;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace ScanTalon.Infrastructure.Pdf;

/// <summary>
/// One PDF page per scanned image, sized to the physical size of the scan.
/// JPEGs are embedded as they are (no re-compression), so quality and file size are kept.
/// With recognized text, each word is laid invisibly over its place in the image, so the PDF can be
/// searched and text selected and copied, while it still looks exactly like the scan.
/// </summary>
/// <remarks>
/// PDFsharp is pinned to 6.2.x (MIT licence); later versions are not permissively licensed.
/// </remarks>
internal sealed class PdfSharpExporter : IPdfExporter
{
    /// <summary>
    /// Font of the invisible text layer. It is never seen, so any font with wide Unicode coverage that every
    /// Windows installation has will do; it only has to contain the recognized characters.
    /// </summary>
    private const string TextFont = "Arial";

    /// <summary>Fully transparent: the text is there for search and copy, the image is what is seen.</summary>
    private static readonly XBrush InvisibleText = new XSolidBrush(XColor.FromArgb(0, 0, 0, 0));

    static PdfSharpExporter()
    {
        // The PDFsharp Core build has no fonts of its own; use the ones Windows has.
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
    }

    /// <summary>Writes the pages to a PDF file on a background thread.</summary>
    /// <param name="pages">The pages in order, each with its recognized text or null for an image-only page.</param>
    /// <param name="path">The PDF file to create; replaced if it exists, and only once the whole PDF is written.</param>
    /// <param name="cancellationToken">Cancels between pages; nothing is written to <paramref name="path"/> then.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    public Task ExportAsync(IReadOnlyList<ExportPage> pages, string path, CancellationToken cancellationToken) =>
        Task.Run(() => Export(pages, path, cancellationToken), cancellationToken);

    /// <summary>Builds the whole document in memory and saves it via a temporary file.</summary>
    private static void Export(IReadOnlyList<ExportPage> pages, string path, CancellationToken cancellationToken)
    {
        using var pdf = new PdfDocument();
        pdf.Info.Title = Path.GetFileNameWithoutExtension(path);
        pdf.Info.Creator = "ScanTalon";

        foreach (var (scanned, text) in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // XImage.FromFile embeds a JPEG's compressed data directly (DCTDecode), without decoding it.
            using var image = XImage.FromFile(scanned.ImagePath);

            // Size from the resolution we scanned at, not from metadata inside the JPEG, which scanners
            // do not always fill in correctly. PDF units are points: 72 per inch.
            var pointsPerPixel = 72.0 / scanned.Resolution;
            var width = image.PixelWidth * pointsPerPixel;
            var height = image.PixelHeight * pointsPerPixel;
            var sideways = scanned.Rotation is 90 or 270;

            // A page turned by 90/270 degrees gets swapped dimensions, so it is shown upright in any viewer.
            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(sideways ? height : width);
            page.Height = XUnit.FromPoint(sideways ? width : height);

            using var gfx = XGraphics.FromPdfPage(page);
            if (text is { Words.Count: > 0 })
            {
                // Underneath the image, in the coordinates of the page as shown (the OCR read the rotated page).
                DrawTextLayer(gfx, text, page.Width.Point / text.ImageWidth, page.Height.Point / text.ImageHeight);
            }

            // Draw the unrotated image centred on the page, turned around the page centre by the page's rotation.
            var state = gfx.Save();
            gfx.TranslateTransform(page.Width.Point / 2, page.Height.Point / 2);
            gfx.RotateTransform(scanned.Rotation);
            gfx.DrawImage(image, -width / 2, -height / 2, width, height);
            gfx.Restore(state);
        }

        // Write next to the target first so a failure never leaves a half-written PDF behind
        // (and never destroys an existing file of the same name).
        var temp = path + ".tmp";
        try
        {
            pdf.Save(temp);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            // A full disk or a target held open by a PDF viewer: leave no stray .tmp next to it.
            File.Delete(temp);
            throw;
        }
    }

    /// <summary>Draws every recognized word as invisible text over its box in the image.</summary>
    /// <param name="gfx">The page's drawing surface.</param>
    /// <param name="text">The OCR result, in pixels of the page as shown.</param>
    /// <param name="scaleX">Points per OCR pixel horizontally.</param>
    /// <param name="scaleY">Points per OCR pixel vertically.</param>
    private static void DrawTextLayer(XGraphics gfx, RecognizedText text, double scaleX, double scaleY)
    {
        foreach (var word in text.Words)
        {
            if (string.IsNullOrWhiteSpace(word.Text) || word.Width <= 0 || word.Height <= 0) continue;

            var boxWidth = word.Width * scaleX;
            var boxHeight = word.Height * scaleY;

            // Size the font to the word's box (90% of its height, since the box includes ascenders and
            // descenders), then stretch it to the box's width, so selecting text in a PDF viewer highlights
            // exactly the word in the image. Unicode encoding keeps non-ASCII letters searchable.
            var font = new XFont(TextFont, Math.Max(1, boxHeight * 0.9), XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
            var measured = gfx.MeasureString(word.Text, font).Width;
            if (measured <= 0) continue;

            var state = gfx.Save();
            gfx.TranslateTransform(word.X * scaleX, word.Y * scaleY);
            gfx.ScaleTransform(boxWidth / measured, 1);
            gfx.DrawString(word.Text, font, InvisibleText, new XRect(0, 0, measured, boxHeight), XStringFormats.CenterLeft);
            gfx.Restore(state);
        }
    }
}
