using System.Text;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.UniversalAccessibility;

namespace ScanTalon.Infrastructure.Pdf;

/// <summary>
/// One PDF page per scanned image, sized to the physical size of the scan.
/// JPEGs are embedded as they are (no re-compression), so quality and file size are kept.
/// With recognized text, each word is laid invisibly over its place in the image, so the PDF can be
/// searched and text selected and copied, while it still looks exactly like the scan.
/// </summary>
/// <remarks>
/// <para>PDFsharp is pinned to 6.2.x (MIT licence); later versions are not permissively licensed.</para>
/// <para>
/// PDF/A: PDFsharp's PDF/A mode embeds the sRGB colour profile and the XMP metadata, and turns
/// transparency off. With transparency off the "invisible" text is drawn opaque, but it lies under the
/// image, so it still cannot be seen while search and copy keep working. PDFsharp declares the file as
/// PDF/A-1a, the accessible level, and insists that everything drawn is tagged; the text layer and the
/// image are tagged as a paragraph and a figure, but a scan has no real reading structure or meaningful
/// image descriptions, so the declaration is corrected to PDF/A-1b, the level a scanned document meets.
/// </para>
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
        PdfFonts.EnsureReady();
    }

    /// <summary>Writes the pages to a PDF file on a background thread.</summary>
    /// <param name="pages">The pages in order, each with its recognized text or null for an image-only page.</param>
    /// <param name="path">The PDF file to create; replaced if it exists, and only once the whole PDF is written.</param>
    /// <param name="options">PDF/A, image quality, and whether to add the pages to the PDF already at <paramref name="path"/>.</param>
    /// <param name="cancellationToken">Cancels between pages; nothing is written to <paramref name="path"/> then.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    public Task ExportAsync(IReadOnlyList<ExportPage> pages, string path, PdfExportOptions options, CancellationToken cancellationToken) =>
        Task.Run(() => ExportCoreAsync(pages, path, options, cancellationToken), cancellationToken);

    /// <summary>Builds the whole document in memory and saves it via a temporary file.</summary>
    private static async Task ExportCoreAsync(IReadOnlyList<ExportPage> pages, string path, PdfExportOptions options, CancellationToken cancellationToken)
    {
        var appending = options.AppendToExisting && File.Exists(path);
        using var pdf = appending ? OpenForAppend(path) : new PdfDocument();
        var details = options.Details ?? new PdfDetails();
        if (!appending || !string.IsNullOrWhiteSpace(details.Title))
            pdf.Info.Title = string.IsNullOrWhiteSpace(details.Title) ? Path.GetFileNameWithoutExtension(path) : details.Title.Trim();
        if (!string.IsNullOrWhiteSpace(details.Author)) pdf.Info.Author = details.Author.Trim();
        pdf.Info.Creator = "ScanTalon";
        WriteFacts(pdf, details, options.PdfA && !appending);
        // PDF/A must open without a password, so there it is left out (the app also hides the field).
        if (details.HasPassword && !options.PdfA)
        {
            pdf.SecuritySettings.UserPassword = details.Password;
            pdf.SecuritySettings.OwnerPassword = details.Password;
            pdf.SecurityHandler.SetEncryptionToV5();
        }

        // PDF/A only for a new file: pages added to an existing PDF follow that file's own rules.
        StructureBuilder? structure = null;
        if (options.PdfA && !appending)
        {
            pdf.SetPdfA();
            // PDFsharp's PDF/A mode also checks that everything drawn belongs to the document structure
            // (as PDF/A-1a and PDF/UA ask), so the text layer and the image are marked up below.
            structure = UAManager.ForDocument(pdf).StructureBuilder;
        }
        var number = 0;

        foreach (var (scanned, text) in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (image, resolution) = await LoadImageAsync(scanned, options.Quality, cancellationToken);
            using var disposeImage = image;

            // Size from the resolution we scanned at, not from metadata inside the JPEG, which scanners
            // do not always fill in correctly. PDF units are points: 72 per inch.
            var pointsPerPixel = 72.0 / resolution;
            var width = image.PixelWidth * pointsPerPixel;
            var height = image.PixelHeight * pointsPerPixel;
            var sideways = scanned.Rotation is 90 or 270;

            // A page turned by 90/270 degrees gets swapped dimensions, so it is shown upright in any viewer.
            var page = pdf.AddPage();
            page.Width = XUnit.FromPoint(sideways ? height : width);
            page.Height = XUnit.FromPoint(sideways ? width : height);

            using var gfx = XGraphics.FromPdfPage(page);
            number++;
            if (text is { Words.Count: > 0 })
            {
                // Underneath the image, in the coordinates of the page as shown (the OCR read the rotated page).
                structure?.BeginElement(PdfBlockLevelElementTag.Paragraph);
                DrawTextLayer(gfx, text, page.Width.Point / text.ImageWidth, page.Height.Point / text.ImageHeight);
                structure?.End();
            }

            // Draw the unrotated image centred on the page, turned around the page centre by the page's rotation.
            // The alternative text is for screen readers inside the file, not part of the app's interface.
            structure?.BeginElement(PdfIllustrationElementTag.Figure, $"Scanned page {number}", new XRect(0, 0, page.Width.Point, page.Height.Point));
            var state = gfx.Save();
            gfx.TranslateTransform(page.Width.Point / 2, page.Height.Point / 2);
            gfx.RotateTransform(scanned.Rotation);
            gfx.DrawImage(image, -width / 2, -height / 2, width, height);
            gfx.Restore(state);
            structure?.End();
        }

        // Write next to the target first so a failure never leaves a half-written PDF behind
        // (and never destroys an existing file of the same name).
        var temp = path + ".tmp";
        try
        {
            pdf.Save(temp);
            if (structure is not null) DeclarePdfA1b(temp);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            // A full disk or a target held open by a PDF viewer: leave no stray .tmp next to it.
            File.Delete(temp);
            throw;
        }
    }

    /// <summary>The page image to embed, and the resolution it has.</summary>
    /// <remarks>
    /// As scanned, <see cref="XImage.FromFile(string)"/> embeds the JPEG's compressed data directly
    /// (DCTDecode), without decoding it. For a smaller file the page is recompressed (and for
    /// <see cref="ImageQuality.Small"/> scaled down) first.
    /// </remarks>
    private static async Task<(XImage Image, double Resolution)> LoadImageAsync(ScannedPage page, ImageQuality quality, CancellationToken cancellationToken)
    {
        if (quality == ImageQuality.Original) return (XImage.FromFile(page.ImagePath), page.Resolution);
        var encoded = await PageEncoder.EncodeAsync(page, DocumentFormat.Jpeg, quality, upright: false, cancellationToken);
        return (XImage.FromStream(new MemoryStream(encoded.Bytes, writable: false)), encoded.Dpi);
    }

    /// <summary>Opens the PDF the pages are added to.</summary>
    /// <exception cref="DomainException"><see cref="ErrorCode.PdfCannotBeOpened"/> when it is password protected or damaged.</exception>
    private static PdfDocument OpenForAppend(string path)
    {
        try
        {
            return PdfReader.Open(path, PdfDocumentOpenMode.Modify);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or IOException or UnauthorizedAccessException))
        {
            throw new DomainException(ErrorCode.PdfCannotBeOpened, Path.GetFileName(path));
        }
    }

    /// <summary>
    /// Writes the subject, the tags and the facts read from the document into the document information.
    /// The facts go under names of their own (<c>/Sender</c>, <c>/Amount</c>, …), except in PDF/A, which
    /// allows only properties its metadata describes.
    /// </summary>
    private static void WriteFacts(PdfDocument pdf, PdfDetails details, bool pdfA)
    {
        if (!string.IsNullOrWhiteSpace(details.Subject)) pdf.Info.Subject = details.Subject.Trim();
        if (!string.IsNullOrWhiteSpace(details.Keywords)) pdf.Info.Keywords = details.Keywords.Trim();
        if (pdfA || details.Properties is null) return;
        foreach (var (name, value) in details.Properties)
            if (name.All(char.IsAsciiLetterOrDigit)) pdf.Info.Elements.SetString("/" + name, value);
    }

    /// <summary>
    /// Changes PDFsharp's "PDF/A-1a" declaration in the XMP metadata to "PDF/A-1b" (see the class remarks).
    /// The metadata stream is stored uncompressed, as PDF/A requires, and the two values have the same
    /// length, so the file's byte offsets stay valid.
    /// </summary>
    internal static void DeclarePdfA1b(string file)
    {
        var bytes = File.ReadAllBytes(file);
        var from = Encoding.ASCII.GetBytes("<pdfaid:conformance>A</pdfaid:conformance>");
        var at = bytes.AsSpan().IndexOf(from);
        if (at < 0) return;
        bytes[at + "<pdfaid:conformance>".Length] = (byte)'B';
        File.WriteAllBytes(file, bytes);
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
