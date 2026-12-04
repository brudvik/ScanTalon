using ScanTalon.Application.Abstractions;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

public sealed record RotatePageCommand(Guid PageId, int Degrees) : IRequest;

public sealed record RotateAllPagesCommand(int Degrees) : IRequest;

public sealed record DeletePageCommand(Guid PageId) : IRequest;

public sealed record MovePageCommand(Guid PageId, int NewIndex) : IRequest;

public sealed record ClearDocumentCommand : IRequest;

internal sealed class PageCommandHandlers(IDocumentSession session, IPageStore store, IPublisher publisher) :
    IRequestHandler<RotatePageCommand>,
    IRequestHandler<RotateAllPagesCommand>,
    IRequestHandler<DeletePageCommand>,
    IRequestHandler<MovePageCommand>,
    IRequestHandler<ClearDocumentCommand>
{
    public Task Handle(RotatePageCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.Rotate(request.PageId, request.Degrees);
        return Changed(cancellationToken);
    }

    public Task Handle(RotateAllPagesCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.RotateAll(request.Degrees);
        return Changed(cancellationToken);
    }

    public Task Handle(DeletePageCommand request, CancellationToken cancellationToken)
    {
        string path;
        lock (session.Lock)
        {
            path = session.Document.Get(request.PageId).ImagePath;
            session.Document.Remove(request.PageId);
        }
        store.Delete(path);
        return Changed(cancellationToken);
    }

    public Task Handle(MovePageCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.Move(request.PageId, request.NewIndex);
        return Changed(cancellationToken);
    }

    public Task Handle(ClearDocumentCommand request, CancellationToken cancellationToken)
    {
        List<string> paths;
        lock (session.Lock) paths = session.Document.Clear().Select(p => p.ImagePath).ToList();
        foreach (var path in paths) store.Delete(path);
        return Changed(cancellationToken);
    }

    private Task Changed(CancellationToken cancellationToken) =>
        publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
}
