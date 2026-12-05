using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Finds pages left behind by a run that ended without tidying up.</summary>
/// <returns>The left-behind sessions, newest first; usually none.</returns>
public sealed record FindRecoverablePagesQuery : IRequest<IReadOnlyList<RecoverableSession>>;

/// <summary>Adds the pages of a left-behind session to the end of the document.</summary>
/// <param name="Id">The session, from <see cref="FindRecoverablePagesQuery"/>.</param>
/// <returns>The number of pages restored.</returns>
public sealed record RecoverPagesCommand(string Id) : IRequest<int>, IChangesDocument;

/// <summary>Deletes the pages of a left-behind session for good.</summary>
/// <param name="Id">The session, from <see cref="FindRecoverablePagesQuery"/>.</param>
public sealed record DiscardRecoverablePagesCommand(string Id) : IRequest;

/// <summary>
/// Handles recovery, and keeps the journal current: after every change to the document the page list is
/// written next to the images.
/// </summary>
internal sealed class RecoveryHandlers(IDocumentSession session, ISessionJournal journal, IPublisher publisher) :
    IRequestHandler<FindRecoverablePagesQuery, IReadOnlyList<RecoverableSession>>,
    IRequestHandler<RecoverPagesCommand, int>,
    IRequestHandler<DiscardRecoverablePagesCommand>,
    INotificationHandler<DocumentChangedNotification>
{
    /// <summary>Lists the left-behind sessions.</summary>
    /// <param name="request">The query (no data).</param>
    /// <param name="cancellationToken">Not used; the check is quick.</param>
    /// <returns>The sessions.</returns>
    public Task<IReadOnlyList<RecoverableSession>> Handle(FindRecoverablePagesQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(journal.FindRecoverable());

    /// <summary>Moves the session's images into this run and adds its pages.</summary>
    /// <param name="request">The session.</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <returns>The number of pages restored.</returns>
    public async Task<int> Handle(RecoverPagesCommand request, CancellationToken cancellationToken)
    {
        var pages = journal.Adopt(request.Id);
        lock (session.Lock)
            foreach (var page in pages)
                session.Document.Add(new ScannedPage(Guid.NewGuid(), page.ImagePath, Math.Max(1, page.Resolution), page.Rotation));
        await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        return pages.Count;
    }

    /// <summary>Deletes the session.</summary>
    /// <param name="request">The session.</param>
    /// <param name="cancellationToken">Not used.</param>
    public Task Handle(DiscardRecoverablePagesCommand request, CancellationToken cancellationToken)
    {
        journal.Discard(request.Id);
        return Task.CompletedTask;
    }

    /// <summary>Writes the journal for the document as it is now.</summary>
    /// <param name="notification">The change (no data).</param>
    /// <param name="cancellationToken">Not used; writing is quick.</param>
    public Task Handle(DocumentChangedNotification notification, CancellationToken cancellationToken)
    {
        List<JournalPage> pages;
        lock (session.Lock) pages = session.Document.Pages.Select(p => new JournalPage(p.ImagePath, p.Resolution, p.Rotation)).ToList();
        journal.Write(pages);
        return Task.CompletedTask;
    }
}
