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
public sealed record SaveActionOutcome(SaveAction Action, bool Succeeded, string Detail);

/// <summary>
/// Runs the actions after saving that apply to the document, one after the other, in their order. One
/// that fails does not stop the others, and never undoes the save: the file is there either way.
/// </summary>
/// <param name="Actions">The actions, with their secrets readable.</param>
/// <param name="Saved">The saved document.</param>
/// <param name="IgnoreConditions">Run them all, whatever their conditions and switch (the test button).</param>
public sealed record RunSaveActionsCommand(IReadOnlyList<SaveAction> Actions, SavedDocument Saved, bool IgnoreConditions = false)
    : IRequest<IReadOnlyList<SaveActionOutcome>>;

/// <summary>Handles <see cref="RunSaveActionsCommand"/>.</summary>
internal sealed class RunSaveActionsHandler(ISaveActionRunner runner, ILogger<RunSaveActionsHandler> logger)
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
            if (!request.IgnoreConditions && !action.AppliesTo(insights.Kind, insights.Sender, request.Saved.Profile)) continue;
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var detail = await runner.RunAsync(action, request.Saved, cancellationToken);
                logger.LogInformation("After saving, {Action} ran: {Detail}", action.Name, detail);
                outcomes.Add(new SaveActionOutcome(action, true, detail));
            }
            catch (DomainException ex) when (ex.Code == ErrorCode.SaveActionFailed)
            {
                logger.LogWarning("After saving, {Action} failed: {Detail}", action.Name, ex.Arguments.ElementAtOrDefault(1));
                outcomes.Add(new SaveActionOutcome(action, false, ex.Arguments.ElementAtOrDefault(1)?.ToString() ?? ""));
            }
        }
        return outcomes;
    }
}
