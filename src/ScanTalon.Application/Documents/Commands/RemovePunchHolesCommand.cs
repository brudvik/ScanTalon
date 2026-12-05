using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Fills the holes of a hole punch along the edges of pages, so filed papers look like fresh ones.</summary>
/// <param name="PageIds">The pages, in any order.</param>
/// <returns>How many holes were filled, on all pages together.</returns>
/// <remarks>A page with holes gets a new image; the old one is kept for undo. Pages without holes are left as they are.</remarks>
public sealed record RemovePunchHolesCommand(IReadOnlyList<Guid> PageIds) : IRequest<int>, IChangesDocument;

/// <summary>Handles <see cref="RemovePunchHolesCommand"/> page by page, reporting progress.</summary>
internal sealed class RemovePunchHolesHandler(
    IDocumentSession session, IPageImageProcessor images, IPageStore store, DocumentHistory history, IPublisher publisher)
    : IRequestHandler<RemovePunchHolesCommand, int>
{
    /// <summary>Looks for holes on each page and switches the pages that had some over to the filled copy.</summary>
    /// <param name="request">The pages.</param>
    /// <param name="cancellationToken">Cancels between pages; pages done so far stay done.</param>
    /// <returns>The number of holes filled.</returns>
    public async Task<int> Handle(RemovePunchHolesCommand request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock) pages = session.Document.Pages.Where(p => request.PageIds.Contains(p.Id)).ToList();

        var holes = 0;
        var changed = false;
        try
        {
            for (var i = 0; i < pages.Count; i++)
            {
                await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count, ExportStage.RemovingHoles), cancellationToken);
                var target = store.NewPath();
                int found;
                try
                {
                    found = await images.RemovePunchHolesAsync(pages[i].ImagePath, target, pages[i].Resolution, cancellationToken);
                }
                catch
                {
                    store.Delete(target);
                    throw;
                }
                if (found == 0)
                {
                    store.Delete(target); // nothing was written, but the path may have been reserved
                    continue;
                }
                string old;
                lock (session.Lock) old = pages[i].ReplaceImage(target);
                history.Release(old);
                holes += found;
                changed = true;
            }
        }
        finally
        {
            if (changed) await publisher.Publish(DocumentChangedNotification.Instance, CancellationToken.None);
        }
        return holes;
    }
}
