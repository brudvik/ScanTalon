using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Crops a page to the part the user marked: cuts away edges, a punched margin or the empty half of a receipt.</summary>
/// <param name="PageId">The page.</param>
/// <param name="Area">The part to keep, in fractions of the page as shown (that is, after its rotation).</param>
/// <remarks>The page gets a new image at full resolution; the old one is kept for undo.</remarks>
public sealed record CropPageCommand(Guid PageId, CropArea Area) : IRequest, IChangesDocument;

/// <summary>Handles <see cref="CropPageCommand"/>.</summary>
internal sealed class CropPageHandler(
    IDocumentSession session, IPageImageProcessor images, IPageStore store, DocumentHistory history, IPublisher publisher)
    : IRequestHandler<CropPageCommand>
{
    /// <summary>Writes the kept part of the page's image as a new image and switches the page over to it.</summary>
    /// <param name="request">The page and the area.</param>
    /// <param name="cancellationToken">Cancels the work; the page then keeps its image.</param>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.CropAreaInvalid"/> when the area is off the page or too small, or
    /// <see cref="ErrorCode.PageNotFound"/> when the page was deleted.
    /// </exception>
    public async Task Handle(CropPageCommand request, CancellationToken cancellationToken)
    {
        if (!request.Area.IsValid) throw new DomainException(ErrorCode.CropAreaInvalid);
        if (request.Area.IsWholePage) return;

        ScannedPage page;
        lock (session.Lock) page = session.Document.Get(request.PageId);

        var target = store.NewPath();
        try
        {
            await images.CropAsync(page.ImagePath, target, request.Area.InImage(page.Rotation), page.Resolution, cancellationToken);
        }
        catch
        {
            store.Delete(target);
            throw;
        }

        string old;
        lock (session.Lock) old = page.ReplaceImage(target);
        history.Release(old);
        await publisher.Publish(DocumentChangedNotification.Instance, CancellationToken.None);
    }
}
