using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.SaveActions;

/// <summary>Hands an action to the runner for its kind (see <see cref="SaveActionKind"/>).</summary>
internal sealed class SaveActionRunner(ProgramAction program, HttpAction http, CopyAction copy, MailAction mail) : ISaveActionRunner
{
    /// <inheritdoc />
    public Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken) => action.Kind switch
    {
        SaveActionKind.Command => program.RunAsync(action, saved, cancellationToken),
        SaveActionKind.Http => http.RunAsync(action, saved, cancellationToken),
        SaveActionKind.Email => mail.RunAsync(action, saved, cancellationToken),
        _ => copy.RunAsync(action, saved, cancellationToken)
    };

    /// <inheritdoc />
    public Task<string> AskAsync(SaveAction action, string json, SavedDocument document, CancellationToken cancellationToken) => action.Kind switch
    {
        SaveActionKind.Command => program.AskAsync(action, json, document, cancellationToken),
        SaveActionKind.Http => http.AskAsync(action, json, document, cancellationToken),
        // Only a program or a web address can answer; the dialog offers "before saving" for those alone.
        _ => throw new DomainException(ErrorCode.SaveActionFailed, action.Name, "only a program or a web address can run before saving")
    };
}
