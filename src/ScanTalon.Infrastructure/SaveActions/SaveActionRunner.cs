using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.SaveActions;

/// <summary>Hands an action to the runner for its kind (see <see cref="SaveActionKind"/>).</summary>
/// <remarks>
/// Receivers are outside ScanTalon's control: a server may answer with a broken character set, drop the
/// connection halfway, or a program may vanish while it runs. Whatever goes wrong comes out of here as a
/// <see cref="DomainException"/> with <see cref="ErrorCode.SaveActionUnavailable"/> (may pass, so queued) or
/// <see cref="ErrorCode.SaveActionFailed"/>, the two the handlers expect, so one action can never stop the
/// save or the actions after it. Only a cancellation the caller asked for passes through as it is.
/// </remarks>
internal sealed class SaveActionRunner(ProgramAction program, HttpAction http, CopyAction copy, MailAction mail) : ISaveActionRunner
{
    /// <inheritdoc />
    public Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken) =>
        GuardAsync(action, cancellationToken, () => action.Kind switch
        {
            SaveActionKind.Command => program.RunAsync(action, saved, cancellationToken),
            SaveActionKind.Http => http.RunAsync(action, saved, cancellationToken),
            SaveActionKind.Email => mail.RunAsync(action, saved, cancellationToken),
            _ => copy.RunAsync(action, saved, cancellationToken)
        });

    /// <inheritdoc />
    public Task<string> AskAsync(SaveAction action, string json, SavedDocument document, CancellationToken cancellationToken) =>
        GuardAsync(action, cancellationToken, () => action.Kind switch
        {
            SaveActionKind.Command => program.AskAsync(action, json, document, cancellationToken),
            SaveActionKind.Http => http.AskAsync(action, json, document, cancellationToken),
            // Only a program or a web address can answer; the dialog offers "before saving" for those alone.
            _ => throw new DomainException(ErrorCode.SaveActionFailed, action.Name, "only a program or a web address can run before saving")
        });

    /// <summary>Runs <paramref name="run"/>, turning any unexpected failure into one of the two known ones.</summary>
    internal static async Task<T> GuardAsync<T>(SaveAction action, CancellationToken cancellationToken, Func<Task<T>> run)
    {
        try
        {
            return await run();
        }
        catch (DomainException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
            // A connection dropped halfway, or a wait that ran out: worth trying again later.
            throw new DomainException(ErrorCode.SaveActionUnavailable, action.Name, ex.Message);
        }
        catch (Exception ex)
        {
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, ex.Message);
        }
    }
}
