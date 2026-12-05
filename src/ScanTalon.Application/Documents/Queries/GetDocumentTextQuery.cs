using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Naming;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Queries;

/// <summary>The recognised text of pages, as plain text: for the clipboard or a .txt file.</summary>
/// <param name="Language">The OCR language to read with.</param>
/// <param name="PageIds">The pages, in any order (they come out in document order); null for every page.</param>
/// <returns>The text, line by line, with an empty line between pages; empty when no text was found.</returns>
/// <remarks>
/// Pages already read for the file name or a searchable PDF come from the cache in <see cref="PageTextReader"/>,
/// so copying the text after saving costs nothing.
/// </remarks>
/// <param name="OnlyIfRead">Only the pages read already (for the name, the details or a searchable PDF): costs nothing, for the text handed on after saving.</param>
public sealed record GetDocumentTextQuery(string Language, IReadOnlyList<Guid>? PageIds = null, bool OnlyIfRead = false) : IRequest<string>;

/// <summary>Handles <see cref="GetDocumentTextQuery"/>, reporting progress page by page.</summary>
internal sealed class GetDocumentTextHandler(IDocumentSession session, PageTextReader textReader, IPublisher publisher)
    : IRequestHandler<GetDocumentTextQuery, string>
{
    /// <summary>Reads each page and joins the lines, top to bottom and left to right.</summary>
    /// <param name="request">The language and the pages.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The text.</returns>
    public async Task<string> Handle(GetDocumentTextQuery request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock)
            pages = session.Document.Pages.Where(p => request.PageIds is null || request.PageIds.Contains(p.Id)).ToList();

        var texts = new List<string>(pages.Count);
        for (var i = 0; i < pages.Count; i++)
        {
            if (request.OnlyIfRead && !textReader.IsRead(pages[i], request.Language)) continue;
            if (!request.OnlyIfRead) await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count), cancellationToken);
            if (await textReader.ReadAsync(pages[i], request.Language, cancellationToken) is not { } text) continue;
            var lines = DocumentFacts.Lines(text).Select(l => l.Text).ToList();
            if (lines.Count > 0) texts.Add(string.Join(Environment.NewLine, lines));
        }
        return string.Join(Environment.NewLine + Environment.NewLine, texts);
    }
}
