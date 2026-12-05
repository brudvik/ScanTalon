using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Puts the pages back as they were before the last change (Ctrl+Z).</summary>
/// <returns>False when there was nothing to undo.</returns>
public sealed record UndoCommand : IRequest<bool>;

/// <summary>Does the last undone change again (Ctrl+Y).</summary>
/// <returns>False when there was nothing to redo.</returns>
public sealed record RedoCommand : IRequest<bool>;

/// <summary>Handles <see cref="UndoCommand"/> and <see cref="RedoCommand"/> through <see cref="DocumentHistory"/>.</summary>
internal sealed class UndoHandlers(DocumentHistory history, IPublisher publisher) :
    IRequestHandler<UndoCommand, bool>, IRequestHandler<RedoCommand, bool>
{
    /// <summary>Undoes the last change and tells the UI.</summary>
    /// <param name="request">The command (no data).</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <returns>Whether anything changed.</returns>
    public Task<bool> Handle(UndoCommand request, CancellationToken cancellationToken) => Changed(history.Undo(), cancellationToken);

    /// <summary>Redoes the last undone change and tells the UI.</summary>
    /// <param name="request">The command (no data).</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    /// <returns>Whether anything changed.</returns>
    public Task<bool> Handle(RedoCommand request, CancellationToken cancellationToken) => Changed(history.Redo(), cancellationToken);

    private async Task<bool> Changed(bool changed, CancellationToken cancellationToken)
    {
        if (changed) await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        return changed;
    }
}
