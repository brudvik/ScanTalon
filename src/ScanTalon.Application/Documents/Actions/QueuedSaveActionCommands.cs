using System.IO;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Documents.Actions;

/// <summary>An action ScanTalon stopped trying, and why.</summary>
/// <param name="Item">The waiting action.</param>
/// <param name="Reason">Why it was given up.</param>
public sealed record GivenUpSaveAction(QueuedSaveAction Item, GiveUpReason Reason);

/// <summary>Why a waiting action is no longer tried.</summary>
public enum GiveUpReason
{
    /// <summary>It waited <see cref="SaveActionQueue.GiveUpAfter"/> without the receiver answering.</summary>
    TooOld,

    /// <summary>The receiver answered, but refused (see <see cref="ErrorCode.SaveActionFailed"/>).</summary>
    Refused,

    /// <summary>The action was removed or turned off meanwhile.</summary>
    ActionGone,

    /// <summary>The saved file was moved or deleted meanwhile.</summary>
    FileGone
}

/// <summary>What a round of trying the waiting actions came to.</summary>
/// <param name="Sent">How many worked this time.</param>
/// <param name="Waiting">How many still wait.</param>
/// <param name="GivenUp">Those no longer tried, to tell the user.</param>
public sealed record QueueRoundResult(int Sent, int Waiting, IReadOnlyList<GivenUpSaveAction> GivenUp)
{
    /// <summary>Nothing happened: nothing was due, or a round was running already.</summary>
    public static QueueRoundResult Nothing(int waiting) => new(0, waiting, []);
}

/// <summary>Tries the waiting actions that are due, or all of them at once.</summary>
/// <param name="Actions">The actions as they are set up now, with their secrets readable.</param>
/// <param name="AllNow">Try every waiting action now, not only those whose wait is over ("Try now", the network came back).</param>
public sealed record RetrySaveActionsCommand(IReadOnlyList<SaveAction> Actions, bool AllNow = false) : IRequest<QueueRoundResult>;

/// <summary>Handles <see cref="RetrySaveActionsCommand"/>.</summary>
internal sealed class RetrySaveActionsHandler(SaveActionQueue queue, ISaveActionRunner runner, SaveActionLog log, ILogger<RetrySaveActionsHandler> logger)
    : IRequestHandler<RetrySaveActionsCommand, QueueRoundResult>
{
    /// <summary>Tries each due action once; the ones that still cannot reach their receiver wait longer.</summary>
    /// <param name="request">The actions now, and whether to try all.</param>
    /// <param name="cancellationToken">Stops between actions.</param>
    /// <returns>How it went.</returns>
    public async Task<QueueRoundResult> Handle(RetrySaveActionsCommand request, CancellationToken cancellationToken)
    {
        if (!await queue.RetryLock.WaitAsync(0, cancellationToken)) return QueueRoundResult.Nothing((await queue.ItemsAsync()).Count);
        try
        {
            if (request.AllNow) await queue.MakeDueAsync();
            var sent = 0;
            var givenUp = new List<GivenUpSaveAction>();
            foreach (var due in (await queue.ItemsAsync()).Where(i => i.NextAttempt <= queue.Now))
            {
                var item = due;
                cancellationToken.ThrowIfCancellationRequested();
                var action = request.Actions.FirstOrDefault(a => a.Enabled && a.Name == item.ActionName);
                var reason = action is null ? GiveUpReason.ActionGone
                    : !item.Document.Files.All(File.Exists) ? GiveUpReason.FileGone
                    : (GiveUpReason?)null;
                if (reason is null)
                {
                    try
                    {
                        var result = await runner.RunAsync(action!, item.Document, cancellationToken);
                        logger.LogInformation("{Action} worked on try {Attempt}", item.ActionName, item.Attempts + 1);
                        log.Add(item.ActionName, item.Document, SaveActionLogKind.Retry, true, result.Detail, result.Link);
                        await queue.RemoveAsync([item.Id]);
                        sent++;
                        continue;
                    }
                    catch (DomainException ex) when (ex.Code == ErrorCode.SaveActionUnavailable)
                    {
                        var detail = ex.Arguments.ElementAtOrDefault(1)?.ToString() ?? "";
                        if (!queue.IsTooOld(item))
                        {
                            await queue.PostponeAsync(item.Id, detail);
                            continue;
                        }
                        item = item with { LastError = detail };
                        reason = GiveUpReason.TooOld;
                    }
                    catch (DomainException ex) when (ex.Code == ErrorCode.SaveActionFailed)
                    {
                        item = item with { LastError = ex.Arguments.ElementAtOrDefault(1)?.ToString() ?? "" };
                        reason = GiveUpReason.Refused;
                    }
                }
                logger.LogWarning("Gave up {Action} for {File} ({Reason}): {Detail}", item.ActionName, item.Document.Files.FirstOrDefault(), reason, item.LastError);
                await queue.RemoveAsync([item.Id]);
                log.Add(item.ActionName, item.Document, SaveActionLogKind.GivenUp, false, item.LastError);
                givenUp.Add(new GivenUpSaveAction(item, reason.Value));
            }
            return new QueueRoundResult(sent, (await queue.ItemsAsync()).Count, givenUp);
        }
        finally
        {
            queue.RetryLock.Release();
        }
    }
}
