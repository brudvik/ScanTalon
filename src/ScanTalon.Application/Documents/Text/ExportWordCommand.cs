using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Text;

/// <summary>Writes the recognised text of pages as an editable Word document (.docx).</summary>
/// <param name="Path">The file to write; an existing one is replaced (the save dialog has asked).</param>
/// <param name="Language">The OCR language to read with.</param>
/// <param name="PageIds">The pages, in any order (they come out in document order); null for every page.</param>
/// <param name="Title">The document's title in its properties, or null.</param>
/// <returns>The number of pages that had text.</returns>
/// <remarks>
/// Each scanned page starts on a new page in the document, its text in paragraphs and headings (see
/// <see cref="TextParagraphs"/>), so a letter or an article can be corrected and reused in a word processor.
/// Pages already read come from the cache, so this costs nothing after a searchable save.
/// </remarks>
public sealed record ExportWordCommand(string Path, string Language, IReadOnlyList<Guid>? PageIds = null, string? Title = null) : IRequest<int>;

/// <summary>Handles <see cref="ExportWordCommand"/>, reporting progress page by page.</summary>
internal sealed class ExportWordHandler(IDocumentSession session, PageTextReader textReader, IWordExporter exporter, IPublisher publisher)
    : IRequestHandler<ExportWordCommand, int>
{
    /// <summary>Reads each page, turns its lines into paragraphs and writes the document.</summary>
    /// <param name="request">The file, the language and the pages.</param>
    /// <param name="cancellationToken">Cancels the reading; no file is written then.</param>
    /// <returns>The number of pages with text; nothing is written when none had any.</returns>
    /// <exception cref="IOException">The file cannot be written, for instance because it is open in a word processor.</exception>
    public async Task<int> Handle(ExportWordCommand request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock)
            pages = session.Document.Pages.Where(p => request.PageIds is null || request.PageIds.Contains(p.Id)).ToList();

        var document = new List<IReadOnlyList<TextParagraph>>(pages.Count);
        for (var i = 0; i < pages.Count; i++)
        {
            await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count), cancellationToken);
            if (await textReader.ReadAsync(pages[i], request.Language, cancellationToken) is not { } text) continue;
            var paragraphs = TextParagraphs.Of(text);
            if (paragraphs.Count > 0) document.Add(paragraphs);
        }
        if (document.Count == 0) return 0;
        await exporter.WriteAsync(request.Path, document, request.Title, cancellationToken);
        return document.Count;
    }
}
