using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Cleans up pages: white paper, or only black and white (see <see cref="CleanupMode"/>).</summary>
/// <param name="Mode">How to clean them up.</param>
/// <param name="PageIds">The pages, in any order.</param>
/// <returns>The number of pages cleaned.</returns>
/// <remarks>Each page gets a new image; the old one is kept for undo.</remarks>
public sealed record CleanPagesCommand(CleanupMode Mode, IReadOnlyList<Guid> PageIds) : IRequest<int>, IChangesDocument;

/// <summary>Handles <see cref="CleanPagesCommand"/> page by page, reporting progress.</summary>
internal sealed class CleanPagesHandler(
    IDocumentSession session, IPageImageProcessor images, IPageStore store, DocumentHistory history, IPublisher publisher)
    : IRequestHandler<CleanPagesCommand, int>
{
    /// <summary>Writes a cleaned copy of each page's image and switches the page over to it.</summary>
    /// <param name="request">The mode and the pages.</param>
    /// <param name="cancellationToken">Cancels between pages; pages already cleaned stay cleaned.</param>
    /// <returns>The number of pages cleaned.</returns>
    public async Task<int> Handle(CleanPagesCommand request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock) pages = session.Document.Pages.Where(p => request.PageIds.Contains(p.Id)).ToList();

        var cleaned = 0;
        try
        {
            for (var i = 0; i < pages.Count; i++)
            {
                await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count, ExportStage.Cleaning), cancellationToken);
                var target = store.NewPath();
                try
                {
                    await images.CleanAsync(pages[i].ImagePath, target, request.Mode, pages[i].Resolution, cancellationToken);
                }
                catch
                {
                    store.Delete(target);
                    throw;
                }
                string old;
                lock (session.Lock) old = pages[i].ReplaceImage(target);
                history.Release(old);
                cleaned++;
            }
        }
        finally
        {
            if (cleaned > 0) await publisher.Publish(DocumentChangedNotification.Instance, CancellationToken.None);
        }
        return cleaned;
    }
}
