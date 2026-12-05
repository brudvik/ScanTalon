using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Saves the document (or some of its pages) as a PDF or as image files.</summary>
/// <param name="Path">The file to write; for JPEG and PNG with several pages, the name the numbered files are based on.</param>
/// <param name="Format">PDF, PDF/A, JPEG, PNG or TIFF.</param>
/// <param name="Quality">How much the images are compressed.</param>
/// <param name="OcrLanguage">
/// Language tag for text recognition. Null saves the images only; set, a PDF gets an invisible,
/// searchable text layer. Ignored for image formats.
/// </param>
/// <param name="PageIds">The pages to save, in document order; null saves every page. Used when a stack is split into several files.</param>
/// <param name="AppendToExisting">Add the pages to the end of the PDF at <paramref name="Path"/> instead of replacing it (PDF only).</param>
/// <param name="Details">Title, author and password of a PDF; ignored for image formats.</param>
/// <remarks>
/// Text recognition runs here, at export, rather than right after scanning: it is slow, and a page
/// may still be rotated, straightened or deleted before the document is saved. Results are cached
/// (see <see cref="PageTextReader"/>), so text read earlier for the file name is not read again.
/// </remarks>
public sealed record ExportDocumentCommand(
    string Path,
    DocumentFormat Format = DocumentFormat.Pdf,
    ImageQuality Quality = ImageQuality.Original,
    string? OcrLanguage = null,
    IReadOnlyList<Guid>? PageIds = null,
    bool AppendToExisting = false,
    PdfDetails? Details = null) : IRequest<ExportResult>;

/// <summary>What an export produced.</summary>
/// <param name="Files">The files written: one for PDF and TIFF, one per page for JPEG and PNG.</param>
/// <param name="PageCount">Pages saved.</param>
/// <param name="WordsRecognized">Words in the text layer; 0 when the PDF is not searchable.</param>
public sealed record ExportResult(IReadOnlyList<string> Files, int PageCount, int WordsRecognized = 0)
{
    /// <summary>The first (usually the only) file written.</summary>
    public string Path => Files[0];
}

/// <summary>What a long save is busy with, for the progress text.</summary>
public enum ExportStage
{
    /// <summary>Recognizing the text of a page.</summary>
    ReadingText,

    /// <summary>Looking for separator sheets to split the stack at.</summary>
    FindingSeparators,

    /// <summary>Reading a page to see which way up it is (see <see cref="TurnUprightCommand"/>).</summary>
    TurningUpright,

    /// <summary>Cleaning up a page (see <see cref="CleanPagesCommand"/>).</summary>
    Cleaning,

    /// <summary>Looking for punched holes on a page (see <see cref="RemovePunchHolesCommand"/>).</summary>
    RemovingHoles
}

/// <summary>Published per page while a save does slow work (text recognition, looking for separator sheets).</summary>
/// <param name="Page">One-based number of the page about to be processed.</param>
/// <param name="PageCount">Pages to process.</param>
/// <param name="Stage">What is being done.</param>
public sealed record ExportProgressNotification(int Page, int PageCount, ExportStage Stage = ExportStage.ReadingText) : INotification;

/// <summary>Handles <see cref="ExportDocumentCommand"/>.</summary>
internal sealed class ExportDocumentHandler(
    IDocumentSession session,
    IPdfExporter pdfExporter,
    IImageExporter imageExporter,
    PageTextReader textReader,
    IPublisher publisher)
    : IRequestHandler<ExportDocumentCommand, ExportResult>
{
    /// <summary>Takes a snapshot of the pages, recognizes their text when asked, and writes the file(s).</summary>
    /// <param name="request">The target, format, quality, OCR language and pages.</param>
    /// <param name="cancellationToken">Cancels the export; no file is left behind half written.</param>
    /// <returns>The files, the page count and the number of words recognized.</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.SaveLocationMissing"/> without a path, <see cref="ErrorCode.DocumentEmpty"/>
    /// without pages, <see cref="ErrorCode.OcrLanguageMissing"/> when the OCR language is not installed,
    /// or <see cref="ErrorCode.PdfCannotBeOpened"/> when the PDF to append to cannot be read.
    /// </exception>
    public async Task<ExportResult> Handle(ExportDocumentCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Path)) throw new DomainException(ErrorCode.SaveLocationMissing);

        // Copy the page list under the lock and work on the copy, so the user can keep editing (or a
        // scan can keep adding pages) while the slow OCR runs; pages added meanwhile are not exported.
        List<ScannedPage> pages;
        lock (session.Lock)
        {
            pages = request.PageIds is null
                ? session.Document.Pages.ToList()
                : session.Document.Pages.Where(p => request.PageIds.Contains(p.Id)).ToList();
        }
        if (pages.Count == 0) throw new DomainException(ErrorCode.DocumentEmpty);

        if (!request.Format.IsPdf())
        {
            var files = await imageExporter.ExportAsync(pages, request.Path, request.Format, request.Quality, cancellationToken);
            return new ExportResult(files, pages.Count);
        }

        var pdfPages = new List<ExportPage>(pages.Count);
        var words = 0;
        for (var i = 0; i < pages.Count; i++)
        {
            RecognizedText? text = null;
            if (request.OcrLanguage is { } language)
            {
                await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count), cancellationToken);
                text = await textReader.ReadAsync(pages[i], language, cancellationToken);
                words += text?.Words.Count ?? 0;
            }
            pdfPages.Add(new ExportPage(pages[i], text));
        }

        var options = new PdfExportOptions(request.Format == DocumentFormat.PdfA, request.Quality, request.AppendToExisting, request.Details);
        await pdfExporter.ExportAsync(pdfPages, request.Path, options, cancellationToken);
        return new ExportResult([request.Path], pages.Count, words);
    }
}
