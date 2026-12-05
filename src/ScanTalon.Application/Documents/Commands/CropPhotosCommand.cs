using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Cuts the photos laid on the glass out of a page, each straightened, as pages of their own.</summary>
/// <param name="PageId">The scanned page holding the photos.</param>
/// <returns>The number of pages the photos became; 0 when none were found and the page was left alone.</returns>
public sealed record CropPhotosCommand(Guid PageId) : IRequest<int>, IChangesDocument;

/// <summary>Handles <see cref="CropPhotosCommand"/>.</summary>
/// <remarks>
/// The page is replaced in place by the photos, in reading order, and keeps its quarter turns. When
/// the work is cancelled or fails, the images already cut are deleted and the page stays as it was.
/// </remarks>
internal sealed class CropPhotosHandler(IDocumentSession session, IPhotoCropper cropper, IPageStore store, DocumentHistory history, IPublisher publisher)
    : IRequestHandler<CropPhotosCommand, int>
{
    /// <summary>Cuts out the photos and puts them in the page's place.</summary>
    /// <param name="request">The page.</param>
    /// <param name="cancellationToken">Cancels the work; the page is then left as it was.</param>
    /// <returns>The number of photos.</returns>
    /// <exception cref="ScanTalon.Domain.DomainException"><see cref="ScanTalon.Domain.ErrorCode.PageNotFound"/> if the page was deleted.</exception>
    public async Task<int> Handle(CropPhotosCommand request, CancellationToken cancellationToken)
    {
        ScannedPage page;
        lock (session.Lock) page = session.Document.Get(request.PageId);

        var written = new List<string>();
        IReadOnlyList<string> images;
        try
        {
            images = await cropper.CropAsync(page.ImagePath, page.Resolution, () =>
            {
                var path = store.NewPath();
                written.Add(path);
                return path;
            }, cancellationToken);
        }
        catch
        {
            foreach (var path in written) store.Delete(path);
            throw;
        }
        if (images.Count == 0) return 0;

        var pages = images.Select(path => new ScannedPage(Guid.NewGuid(), path, page.Resolution, page.Rotation)).ToList();
        try
        {
            lock (session.Lock) session.Document.Replace(page.Id, pages);
        }
        catch
        {
            foreach (var path in images) store.Delete(path);
            throw;
        }
        history.Release(page.ImagePath);
        await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        return pages.Count;
    }
}
