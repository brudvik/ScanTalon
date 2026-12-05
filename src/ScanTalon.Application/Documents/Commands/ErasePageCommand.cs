using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Wipes a part of a page clean that the user marked: a finger, a stamp, a coffee ring or a handwritten note.</summary>
/// <param name="PageId">The page.</param>
/// <param name="Area">The part to wipe, in fractions of the page as shown (that is, after its rotation).</param>
/// <remarks>The part is filled with the colour of the paper around it; the page gets a new image and the old one is kept for undo.</remarks>
public sealed record ErasePageCommand(Guid PageId, PageArea Area) : IRequest, IChangesDocument;

/// <summary>Handles <see cref="ErasePageCommand"/>.</summary>
internal sealed class ErasePageHandler(
    IDocumentSession session, IPageImageProcessor images, IPageStore store, DocumentHistory history, IPublisher publisher)
    : IRequestHandler<ErasePageCommand>
{
    /// <summary>Writes a copy of the page with the part wiped and switches the page over to it.</summary>
    /// <param name="request">The page and the area.</param>
    /// <param name="cancellationToken">Cancels the work; the page then keeps its image.</param>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.PageAreaInvalid"/> when the area is off the page or too small, or
    /// <see cref="ErrorCode.PageNotFound"/> when the page was deleted.
    /// </exception>
    public async Task Handle(ErasePageCommand request, CancellationToken cancellationToken)
    {
        if (!request.Area.IsValid) throw new DomainException(ErrorCode.PageAreaInvalid);

        ScannedPage page;
        lock (session.Lock) page = session.Document.Get(request.PageId);

        var target = store.NewPath();
        try
        {
            await images.EraseAsync(page.ImagePath, target, request.Area.InImage(page.Rotation), page.Resolution, cancellationToken);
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
