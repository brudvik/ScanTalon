using ScanTalon.Application.Documents;
using MediatR;

namespace ScanTalon.Application.Behaviors;

/// <summary>
/// Records the document's pages before every command marked <see cref="IChangesDocument"/>, so it can
/// be undone, without each handler knowing about undo.
/// </summary>
/// <remarks>
/// The state is kept also when the command fails or is cancelled halfway: the pages a cancelled scan
/// already added are a change the user may want to undo. When nothing changed, nothing is kept.
/// </remarks>
internal sealed class HistoryBehavior<TRequest, TResponse>(DocumentHistory history) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    /// <summary>Runs the command between <see cref="DocumentHistory.Begin"/> and <see cref="DocumentHistory.Finish"/>.</summary>
    /// <param name="request">The command.</param>
    /// <param name="next">The handler.</param>
    /// <param name="cancellationToken">Passed on to the handler.</param>
    /// <returns>The handler's result.</returns>
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is not IChangesDocument) return await next();
        var begun = history.Begin();
        try
        {
            return await next();
        }
        finally
        {
            history.Finish(begun);
        }
    }
}
