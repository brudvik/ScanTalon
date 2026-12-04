using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Saves the whole document as one PDF file, optionally with a searchable text layer.</summary>
/// <param name="Path">The PDF file to write; overwritten when it exists.</param>
/// <param name="OcrLanguage">Language tag for text recognition. Null saves the images only; set, the PDF gets an invisible, searchable text layer.</param>
/// <remarks>
/// Text recognition runs here, at export, rather than right after scanning: it is slow, and a page
/// may still be rotated, straightened or deleted before the document is saved.
/// </remarks>
public sealed record ExportPdfCommand(string Path, string? OcrLanguage = null) : IRequest<ExportPdfResult>;

/// <summary>What an export produced.</summary>
/// <param name="Path">The PDF file that was written.</param>
/// <param name="PageCount">Pages in the PDF.</param>
/// <param name="WordsRecognized">Words in the text layer; 0 when the PDF is not searchable.</param>
public sealed record ExportPdfResult(string Path, int PageCount, int WordsRecognized = 0);

/// <summary>Published per page while text is recognized during export.</summary>
/// <param name="Page">One-based number of the page about to be recognized.</param>
/// <param name="PageCount">Pages in the export.</param>
/// <remarks>Only published when <see cref="ExportPdfCommand.OcrLanguage"/> is set; without OCR the export is quick.</remarks>
public sealed record ExportProgressNotification(int Page, int PageCount) : INotification;

/// <summary>Handles <see cref="ExportPdfCommand"/>.</summary>
internal sealed class ExportPdfHandler(
    IDocumentSession session,
    IPdfExporter exporter,
    ITextRecognizer recognizer,
    IPublisher publisher,
    ILogger<ExportPdfHandler> logger)
    : IRequestHandler<ExportPdfCommand, ExportPdfResult>
{
    /// <summary>
    /// Takes a snapshot of the pages, recognizes their text when asked, and writes the PDF.
    /// </summary>
    /// <param name="request">The target file and the OCR language.</param>
    /// <param name="cancellationToken">Cancels the export; no file is left behind half written by the exporter.</param>
    /// <returns>The file, the page count and the number of words recognized.</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.SaveLocationMissing"/> without a path, <see cref="ErrorCode.DocumentEmpty"/>
    /// without pages, or <see cref="ErrorCode.OcrLanguageMissing"/> when the OCR language is not installed.
    /// </exception>
    public async Task<ExportPdfResult> Handle(ExportPdfCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Path)) throw new DomainException(ErrorCode.SaveLocationMissing);

        // Copy the page list under the lock and work on the copy, so the user can keep editing (or a
        // scan can keep adding pages) while the slow OCR runs; pages added meanwhile are not exported.
        List<ScannedPage> pages;
        lock (session.Lock) pages = session.Document.Pages.ToList();
        if (pages.Count == 0) throw new DomainException(ErrorCode.DocumentEmpty);

        var pdfPages = new List<ExportPage>(pages.Count);
        var words = 0;
        for (var i = 0; i < pages.Count; i++)
        {
            RecognizedText? text = null;
            if (request.OcrLanguage is { } language)
            {
                await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count), cancellationToken);
                try
                {
                    text = await recognizer.RecognizeAsync(pages[i].ImagePath, pages[i].Rotation, language, cancellationToken);
                    words += text.Words.Count;
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not DomainException)
                {
                    // One unreadable page should not stop the whole PDF; it just is not searchable.
                    // A DomainException (missing language pack) would fail for every page, so it is
                    // passed on to the user instead.
                    logger.LogWarning(ex, "Text recognition failed for page {Page}", i + 1);
                }
            }
            pdfPages.Add(new ExportPage(pages[i], text));
        }

        await exporter.ExportAsync(pdfPages, request.Path, cancellationToken);
        return new ExportPdfResult(request.Path, pages.Count, words);
    }
}
