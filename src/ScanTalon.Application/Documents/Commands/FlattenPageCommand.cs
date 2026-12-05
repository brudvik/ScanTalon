using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Flattens a page whose lines bend, such as a book page scanned on the glass.</summary>
/// <param name="PageId">The page.</param>
/// <param name="Language">The OCR language to find the text lines with.</param>
/// <remarks>
/// The page's text is read (or taken from the cache) to find its lines; the flattened image replaces the
/// page's, undoably, and its text is read anew next time, as the image file changes.
/// </remarks>
public sealed record FlattenPageCommand(Guid PageId, string Language) : IRequest<FlattenOutcome>, IChangesDocument;

/// <summary>Handles <see cref="FlattenPageCommand"/>.</summary>
internal sealed class FlattenPageHandler(
    IDocumentSession session,
    PageTextReader textReader,
    IPageFlattener flattener,
    IPageStore store,
    DocumentHistory history,
    IPublisher publisher,
    ILogger<FlattenPageHandler> logger) : IRequestHandler<FlattenPageCommand, FlattenOutcome>
{
    /// <summary>Reads the page's lines and, when they bend, replaces its image with a flattened copy.</summary>
    /// <param name="request">The page and the language.</param>
    /// <param name="cancellationToken">Cancels the reading or the flattening; the page then keeps its image.</param>
    /// <returns>What it came to.</returns>
    /// <exception cref="ScanTalon.Domain.DomainException"><see cref="ScanTalon.Domain.ErrorCode.PageNotFound"/> if the page was deleted.</exception>
    public async Task<FlattenOutcome> Handle(FlattenPageCommand request, CancellationToken cancellationToken)
    {
        ScannedPage page;
        lock (session.Lock) page = session.Document.Get(request.PageId);
        var (image, rotation) = (page.ImagePath, page.Rotation);

        if (await textReader.ReadAsync(page, request.Language, cancellationToken) is not { } text) return FlattenOutcome.NotEnoughText;

        // A new file, as for straightening: the old image may still be shown, and undo goes back to it.
        var target = store.NewPath();
        FlattenOutcome outcome;
        try
        {
            outcome = await flattener.FlattenAsync(image, target, rotation, text, page.Resolution, cancellationToken);
        }
        catch
        {
            store.Delete(target);
            throw;
        }
        if (outcome != FlattenOutcome.Flattened)
        {
            store.Delete(target);
            return outcome;
        }

        string old;
        lock (session.Lock) old = page.ReplaceImage(target);
        history.Release(old);
        logger.LogInformation("Page flattened");
        await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        return outcome;
    }
}
