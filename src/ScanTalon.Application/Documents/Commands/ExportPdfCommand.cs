using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Documents.Commands;

/// <param name="OcrLanguage">Language tag for text recognition. Null saves the images only; set, the PDF gets an invisible, searchable text layer.</param>
public sealed record ExportPdfCommand(string Path, string? OcrLanguage = null) : IRequest<ExportPdfResult>;

/// <param name="WordsRecognized">Words in the text layer; 0 when the PDF is not searchable.</param>
public sealed record ExportPdfResult(string Path, int PageCount, int WordsRecognized = 0);

/// <summary>Published per page while text is recognized during export.</summary>
public sealed record ExportProgressNotification(int Page, int PageCount) : INotification;

internal sealed class ExportPdfHandler(
    IDocumentSession session,
    IPdfExporter exporter,
    ITextRecognizer recognizer,
    IPublisher publisher,
    ILogger<ExportPdfHandler> logger)
    : IRequestHandler<ExportPdfCommand, ExportPdfResult>
{
    public async Task<ExportPdfResult> Handle(ExportPdfCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Path)) throw new DomainException("Velg hvor PDF-en skal lagres.");

        List<ScannedPage> pages;
        lock (session.Lock) pages = session.Document.Pages.ToList();
        if (pages.Count == 0) throw new DomainException("Dokumentet har ingen sider ennå.");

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
                    logger.LogWarning(ex, "Tekstgjenkjenning feilet for side {Page}", i + 1);
                }
            }
            pdfPages.Add(new ExportPage(pages[i], text));
        }

        await exporter.ExportAsync(pdfPages, request.Path, cancellationToken);
        return new ExportPdfResult(request.Path, pages.Count, words);
    }
}
