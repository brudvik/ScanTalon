using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Search;

/// <summary>Finds a word or phrase in the document's text, reading pages that have not been read yet.</summary>
/// <param name="Text">What to look for (see <see cref="TextSearch"/> for how words match).</param>
/// <param name="Language">The OCR language to read pages in.</param>
/// <remarks>
/// The first search reads every page, which takes a moment per page; the text is cached (see
/// <see cref="PageTextReader"/>), so later searches, copying the text and a searchable PDF are quick.
/// </remarks>
public sealed record SearchDocumentQuery(string Text, string Language) : IRequest<IReadOnlyList<SearchHit>>;

/// <summary>One place the search text was found.</summary>
/// <param name="PageId">The page.</param>
/// <param name="Boxes">The words of the hit, in fractions of the page as shown.</param>
public sealed record SearchHit(Guid PageId, IReadOnlyList<TextBox> Boxes);

/// <summary>Handles <see cref="SearchDocumentQuery"/>, reporting progress page by page.</summary>
internal sealed class SearchDocumentHandler(IDocumentSession session, PageTextReader textReader, IPublisher publisher)
    : IRequestHandler<SearchDocumentQuery, IReadOnlyList<SearchHit>>
{
    /// <summary>Reads each page (from the cache when it can) and collects the hits in document order.</summary>
    /// <param name="request">The text and the language.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The hits, page by page and in reading order on each page; empty when nothing was found.</returns>
    public async Task<IReadOnlyList<SearchHit>> Handle(SearchDocumentQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Text)) return [];
        List<ScannedPage> pages;
        lock (session.Lock) pages = session.Document.Pages.ToList();

        var hits = new List<SearchHit>();
        for (var i = 0; i < pages.Count; i++)
        {
            await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count), cancellationToken);
            if (await textReader.ReadAsync(pages[i], request.Language, cancellationToken) is not { } text) continue;
            hits.AddRange(TextSearch.Find(text, request.Text).Select(boxes => new SearchHit(pages[i].Id, boxes)));
        }
        return hits;
    }
}
