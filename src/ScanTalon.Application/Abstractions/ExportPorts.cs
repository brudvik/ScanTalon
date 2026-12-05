using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Abstractions;

/// <summary>A scanned page, plus the text found on it when the PDF should be searchable.</summary>
/// <param name="Page">The page to export, with its rotation and resolution.</param>
/// <param name="Text">The recognized text for the invisible text layer; null when the page is exported as an image only.</param>
public sealed record ExportPage(ScannedPage Page, RecognizedText? Text);

/// <summary>How a PDF is written.</summary>
/// <param name="PdfA">Write PDF/A-1b for archiving (embedded colour profile and metadata, no transparency).</param>
/// <param name="Quality">How much the page images are recompressed; <see cref="ImageQuality.Original"/> embeds them as scanned.</param>
/// <param name="AppendToExisting">
/// Add the pages at the end of the PDF that is already at the path, keeping its own pages as they are,
/// instead of replacing the file.
/// </param>
public sealed record PdfExportOptions(bool PdfA = false, ImageQuality Quality = ImageQuality.Original, bool AppendToExisting = false);

/// <summary>Writes the document as a PDF file.</summary>
public interface IPdfExporter
{
    /// <summary>Writes one PDF page per scanned page, sized from the image's pixels and resolution.</summary>
    /// <param name="pages">The pages in document order.</param>
    /// <param name="path">The target file; overwritten when it exists, unless <see cref="PdfExportOptions.AppendToExisting"/>.</param>
    /// <param name="options">PDF/A, image quality and whether to append.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <exception cref="ScanTalon.Domain.DomainException">
    /// <see cref="ScanTalon.Domain.ErrorCode.PdfCannotBeOpened"/> when the PDF to append to is protected or damaged.
    /// </exception>
    Task ExportAsync(IReadOnlyList<ExportPage> pages, string path, PdfExportOptions options, CancellationToken cancellationToken);
}

/// <summary>Writes the pages as image files (JPEG, PNG or TIFF), and measures what a format costs.</summary>
public interface IImageExporter
{
    /// <summary>Writes the pages, turned upright as they are shown.</summary>
    /// <param name="pages">The pages in document order.</param>
    /// <param name="path">
    /// The file chosen by the user. TIFF puts every page in this one file. JPEG and PNG write one file
    /// per page: a single page goes to this path, several get a number ("Letter-1.jpg", "Letter-2.jpg").
    /// </param>
    /// <param name="format">JPEG, PNG or TIFF.</param>
    /// <param name="quality">The compression (JPEG) and, for <see cref="ImageQuality.Small"/>, the reduced resolution.</param>
    /// <param name="cancellationToken">Cancels between pages.</param>
    /// <returns>The files written, in page order.</returns>
    Task<IReadOnlyList<string>> ExportAsync(IReadOnlyList<ScannedPage> pages, string path, DocumentFormat format, ImageQuality quality, CancellationToken cancellationToken);

    /// <summary>How many bytes one page takes as an image in the given format and quality.</summary>
    /// <param name="page">The page to measure.</param>
    /// <param name="format">The format; the PDF formats are measured as the JPEG they embed.</param>
    /// <param name="quality">The quality.</param>
    /// <param name="cancellationToken">Cancels the measurement.</param>
    /// <returns>The encoded size in bytes.</returns>
    /// <remarks>Used to estimate the size of the saved file before saving: one page is encoded, the rest is scaled from it.</remarks>
    Task<long> MeasureAsync(ScannedPage page, DocumentFormat format, ImageQuality quality, CancellationToken cancellationToken);
}
