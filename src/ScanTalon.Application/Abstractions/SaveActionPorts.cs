using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Abstractions;

/// <summary>Carries out one <see cref="SaveAction"/>: starts the program, makes the HTTP call, or copies the files.</summary>
public interface ISaveActionRunner
{
    /// <summary>Runs <paramref name="action"/> for <paramref name="saved"/>, ignoring its conditions (the caller checked them).</summary>
    /// <param name="action">The action, with its secrets readable (header values unprotected).</param>
    /// <param name="saved">The saved document.</param>
    /// <param name="cancellationToken">Stops waiting; a started program is ended.</param>
    /// <returns>A short account of what happened, e.g. "HTTP 201 Created" or "Exit code 0", for the test button.</returns>
    /// <exception cref="Domain.DomainException"><see cref="Domain.ErrorCode.SaveActionFailed"/> with what went wrong.</exception>
    Task<string> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken);
}

/// <summary>Keeps the actions waiting to be tried again (see <see cref="SaveActionQueue"/>) between runs of ScanTalon.</summary>
public interface ISaveActionQueueStore
{
    /// <summary>The waiting actions; none when nothing was kept or the file cannot be read.</summary>
    IReadOnlyList<QueuedSaveAction> Load();

    /// <summary>Replaces what is kept with <paramref name="items"/>.</summary>
    void Save(IReadOnlyList<QueuedSaveAction> items);
}
