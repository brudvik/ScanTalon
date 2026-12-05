using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>
/// Reads the text of every page that is not read yet, quietly in the background, so searching, naming
/// and a searchable PDF find it ready instead of reading every page when the user is waiting.
/// </summary>
/// <param name="Language">The OCR language to read pages in.</param>
/// <remarks>
/// The app sends this a moment after the pages change, also in the middle of a scan: the scanner then
/// spends seconds per page, which is plenty to read the page before. The pages are read one by one and in
/// order, and the reading stops when the token is cancelled (the pages changed again). Pages removed
/// meanwhile are skipped. Changes nothing in the document, so it is not an undo step.
/// </remarks>
public sealed record ReadTextAheadCommand(string Language) : IRequest<int>;

/// <summary>Handles <see cref="ReadTextAheadCommand"/>.</summary>
internal sealed class ReadTextAheadHandler(IDocumentSession session, PageTextReader textReader)
    : IRequestHandler<ReadTextAheadCommand, int>
{
    /// <summary>Reads the pages not read yet, in document order.</summary>
    /// <param name="request">The language.</param>
    /// <param name="cancellationToken">Stops the reading after the current page.</param>
    /// <returns>How many pages were read now (0 when all were read already).</returns>
    public async Task<int> Handle(ReadTextAheadCommand request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock) pages = session.Document.Pages.ToList();

        var read = 0;
        foreach (var page in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (textReader.IsRead(page, request.Language)) continue;
            bool stillThere;
            lock (session.Lock) stillThere = session.Document.Pages.Contains(page);
            if (!stillThere) continue;
            await textReader.ReadAsync(page, request.Language, cancellationToken);
            read++;
        }
        return read;
    }
}
