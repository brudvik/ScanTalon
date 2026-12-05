using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.SaveActions;

/// <summary>Hands an action to the runner for its kind (see <see cref="SaveActionKind"/>).</summary>
internal sealed class SaveActionRunner(ProgramAction program, HttpAction http, CopyAction copy) : ISaveActionRunner
{
    /// <inheritdoc />
    public Task<string> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken) => action.Kind switch
    {
        SaveActionKind.Command => program.RunAsync(action, saved, cancellationToken),
        SaveActionKind.Http => http.RunAsync(action, saved, cancellationToken),
        _ => copy.RunAsync(action, saved, cancellationToken)
    };
}
