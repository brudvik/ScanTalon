using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Documents.Actions;

/// <summary>How one action went.</summary>
/// <param name="Action">The action.</param>
/// <param name="Succeeded">True when it did its work.</param>
/// <param name="Detail">What happened ("HTTP 201 Created"), or what went wrong.</param>
/// <param name="Queued">It failed because the receiver could not be reached, and waits in <see cref="SaveActionQueue"/> to be tried again.</param>
/// <param name="Link">Where the receiver put the document, when it said so.</param>
public sealed record SaveActionOutcome(SaveAction Action, bool Succeeded, string Detail, bool Queued = false, string? Link = null);

/// <summary>
/// Runs the actions after saving that apply to the document, one after the other, in their order. One
/// that fails does not stop the others, and never undoes the save: the file is there either way.
/// </summary>
/// <param name="Actions">The actions, with their secrets readable.</param>
/// <param name="Saved">The saved document.</param>
/// <param name="IgnoreConditions">Run them all, whatever their conditions and switch (the test button).</param>
/// <param name="QueueUnavailable">Put an action whose receiver cannot be reached in the queue, to try it again later; not for a test.</param>
/// <param name="LogAs">How the runs are written in <see cref="SaveActionLog"/>.</param>
public sealed record RunSaveActionsCommand(
    IReadOnlyList<SaveAction> Actions, SavedDocument Saved, bool IgnoreConditions = false, bool QueueUnavailable = true, SaveActionLogKind LogAs = SaveActionLogKind.Run)
    : IRequest<IReadOnlyList<SaveActionOutcome>>;

/// <summary>Handles <see cref="RunSaveActionsCommand"/>.</summary>
internal sealed class RunSaveActionsHandler(ISaveActionRunner runner, SaveActionQueue queue, SaveActionLog log, ILogger<RunSaveActionsHandler> logger)
    : IRequestHandler<RunSaveActionsCommand, IReadOnlyList<SaveActionOutcome>>
{
    /// <summary>Runs the applying actions and reports each.</summary>
    /// <param name="request">The actions and the document.</param>
    /// <param name="cancellationToken">Stops before the next action and ends a running program.</param>
    /// <returns>An outcome per action run; empty when none applied.</returns>
    public async Task<IReadOnlyList<SaveActionOutcome>> Handle(RunSaveActionsCommand request, CancellationToken cancellationToken)
    {
        var insights = request.Saved.Insights;
        var outcomes = new List<SaveActionOutcome>();
        foreach (var action in request.Actions)
        {
            // Steps before saving ran already, when the file was planned.
            if (!request.IgnoreConditions && (action.BeforeSave || !action.AppliesTo(insights.Kind, insights.Sender, request.Saved.Profile))) continue;
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var result = await runner.RunAsync(action, request.Saved, cancellationToken);
                logger.LogInformation("After saving, {Action} ran: {Detail}", action.Name, result.Detail);
                log.Add(action.Name, request.Saved, request.LogAs, true, result.Detail, result.Link);
                outcomes.Add(new SaveActionOutcome(action, true, result.Detail, Link: result.Link));
            }
            catch (DomainException ex) when (ex.Code is ErrorCode.SaveActionFailed or ErrorCode.SaveActionUnavailable)
            {
                var detail = ex.Arguments.ElementAtOrDefault(1)?.ToString() ?? "";
                var queued = ex.Code == ErrorCode.SaveActionUnavailable && request.QueueUnavailable;
                if (queued) await queue.AddAsync(action.Name, request.Saved, detail);
                logger.LogWarning("After saving, {Action} failed{Queued}: {Detail}", action.Name, queued ? " and waits to be tried again" : "", detail);
                log.Add(action.Name, request.Saved, queued ? SaveActionLogKind.Queued : request.LogAs, false, detail);
                outcomes.Add(new SaveActionOutcome(action, false, detail, queued));
            }
        }
        return outcomes;
    }
}
