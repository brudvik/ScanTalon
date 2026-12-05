using ScanTalon.Application.Abstractions;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Turns one page by a multiple of 90°.</summary>
/// <param name="PageId">The page to turn.</param>
/// <param name="Degrees">Clockwise degrees; negative turns counter-clockwise. Must be a multiple of 90.</param>
public sealed record RotatePageCommand(Guid PageId, int Degrees) : IRequest, IChangesDocument;

/// <summary>Turns every page by a multiple of 90°, e.g. for a stack that was fed sideways or upside down.</summary>
/// <param name="Degrees">Clockwise degrees; negative turns counter-clockwise. Must be a multiple of 90.</param>
public sealed record RotateAllPagesCommand(int Degrees) : IRequest, IChangesDocument;

/// <summary>Removes one page from the document and deletes its image.</summary>
/// <param name="PageId">The page to delete.</param>
public sealed record DeletePageCommand(Guid PageId) : IRequest, IChangesDocument;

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
    IRequestHandler<RotatePageCommand>,
    IRequestHandler<RotateAllPagesCommand>,
    IRequestHandler<DeletePageCommand>,
    IRequestHandler<MovePageCommand>,
    IRequestHandler<ClearDocumentCommand>
{
    /// <summary>Turns the page. Only the stored rotation changes; the image file is untouched, so this is lossless.</summary>
    /// <param name="request">The page and the angle.</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <exception cref="ScanTalon.Domain.DomainException">
    /// <see cref="ScanTalon.Domain.ErrorCode.PageNotFound"/> or <see cref="ScanTalon.Domain.ErrorCode.RotationNotRightAngle"/>.
    /// </exception>
    public Task Handle(RotatePageCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.Rotate(request.PageId, request.Degrees);
        return Changed(cancellationToken);
    }

    /// <summary>Turns every page; lossless like <see cref="Handle(RotatePageCommand, CancellationToken)"/>.</summary>
    /// <param name="request">The angle.</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <exception cref="ScanTalon.Domain.DomainException"><see cref="ScanTalon.Domain.ErrorCode.RotationNotRightAngle"/>.</exception>
    public Task Handle(RotateAllPagesCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.RotateAll(request.Degrees);
        return Changed(cancellationToken);
    }

    /// <summary>Removes the page from the document, then deletes its image file.</summary>
    /// <param name="request">The page.</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <exception cref="ScanTalon.Domain.DomainException"><see cref="ScanTalon.Domain.ErrorCode.PageNotFound"/> if it was already deleted.</exception>
    public Task Handle(DeletePageCommand request, CancellationToken cancellationToken)
    {
        string path;
        lock (session.Lock)
        {
            path = session.Document.Get(request.PageId).ImagePath;
            session.Document.Remove(request.PageId);
        }
        history.Release(path);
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
