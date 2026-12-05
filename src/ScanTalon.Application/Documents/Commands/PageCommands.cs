using ScanTalon.Application.Abstractions;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Turns some pages by a multiple of 90°: the page or pages selected in the list.</summary>
/// <param name="PageIds">The pages to turn; one undo step for all of them.</param>
/// <param name="Degrees">Clockwise degrees; negative turns counter-clockwise. Must be a multiple of 90.</param>
public sealed record RotatePagesCommand(IReadOnlyList<Guid> PageIds, int Degrees) : IRequest, IChangesDocument;

/// <summary>Turns every page by a multiple of 90°, e.g. for a stack that was fed sideways or upside down.</summary>
/// <param name="Degrees">Clockwise degrees; negative turns counter-clockwise. Must be a multiple of 90.</param>
public sealed record RotateAllPagesCommand(int Degrees) : IRequest, IChangesDocument;

/// <summary>Removes some pages from the document and deletes their images (once no undo step needs them).</summary>
/// <param name="PageIds">The pages to delete; one undo step for all of them.</param>
public sealed record DeletePagesCommand(IReadOnlyList<Guid> PageIds) : IRequest, IChangesDocument;

/// <summary>Moves one page to a new position (drag and drop in the page list).</summary>
/// <param name="PageId">The page to move.</param>
/// <param name="NewIndex">Zero-based position after the move; clamped to the valid range.</param>
public sealed record MovePageCommand(Guid PageId, int NewIndex) : IRequest, IChangesDocument;

/// <summary>Removes every page, deletes their images and forgets any pending duplex batch; starts a new document.</summary>
public sealed record ClearDocumentCommand : IRequest, IChangesDocument;

/// <summary>Handles the simple page edits. Each changes the document under the lock and then publishes <see cref="DocumentChangedNotification"/>.</summary>
/// <remarks>
/// Image files are deleted only after the lock is released, because disk access must not hold up
/// other users of the document (see <see cref="IDocumentSession"/>).
/// </remarks>
internal sealed class PageCommandHandlers(IDocumentSession session, DocumentHistory history, IPublisher publisher) :
    IRequestHandler<RotatePagesCommand>,
    IRequestHandler<RotateAllPagesCommand>,
    IRequestHandler<DeletePagesCommand>,
    IRequestHandler<MovePageCommand>,
    IRequestHandler<ClearDocumentCommand>
{
    /// <summary>Turns the pages. Only the stored rotation changes; the image files are untouched, so this is lossless.</summary>
    /// <param name="request">The pages and the angle.</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <exception cref="ScanTalon.Domain.DomainException">
    /// <see cref="ScanTalon.Domain.ErrorCode.PageNotFound"/> or <see cref="ScanTalon.Domain.ErrorCode.RotationNotRightAngle"/>.
    /// </exception>
    public Task Handle(RotatePagesCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock)
            foreach (var id in request.PageIds) session.Document.Rotate(id, request.Degrees);
        return Changed(cancellationToken);
    }

    /// <summary>Turns every page; lossless like <see cref="Handle(RotatePagesCommand, CancellationToken)"/>.</summary>
    /// <param name="request">The angle.</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <exception cref="ScanTalon.Domain.DomainException"><see cref="ScanTalon.Domain.ErrorCode.RotationNotRightAngle"/>.</exception>
    public Task Handle(RotateAllPagesCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.RotateAll(request.Degrees);
        return Changed(cancellationToken);
    }

    /// <summary>Removes the pages from the document, then releases their image files.</summary>
    /// <param name="request">The pages.</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <exception cref="ScanTalon.Domain.DomainException"><see cref="ScanTalon.Domain.ErrorCode.PageNotFound"/> if one was already deleted; none is then removed.</exception>
    public Task Handle(DeletePagesCommand request, CancellationToken cancellationToken)
    {
        List<string> paths;
        lock (session.Lock)
        {
            // Look every page up first, so a missing one throws before anything is removed.
            paths = request.PageIds.Select(id => session.Document.Get(id).ImagePath).ToList();
            foreach (var id in request.PageIds) session.Document.Remove(id);
        }
        foreach (var path in paths) history.Release(path);
        return Changed(cancellationToken);
    }

    /// <summary>Moves the page.</summary>
    /// <param name="request">The page and its new position.</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <exception cref="ScanTalon.Domain.DomainException"><see cref="ScanTalon.Domain.ErrorCode.PageNotFound"/> if it was deleted meanwhile.</exception>
    public Task Handle(MovePageCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.Move(request.PageId, request.NewIndex);
        return Changed(cancellationToken);
    }

    /// <summary>Empties the document, then deletes every image file it referenced.</summary>
    /// <param name="request">The command (no data).</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    public Task Handle(ClearDocumentCommand request, CancellationToken cancellationToken)
    {
        List<string> paths;
        lock (session.Lock) paths = session.Document.Clear().Select(p => p.ImagePath).ToList();
        foreach (var path in paths) history.Release(path);
        return Changed(cancellationToken);
    }

    /// <summary>Tells the UI to reload the document.</summary>
    private Task Changed(CancellationToken cancellationToken) =>
        publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
}
