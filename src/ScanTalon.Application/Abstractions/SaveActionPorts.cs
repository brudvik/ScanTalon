using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Abstractions;

/// <summary>What an action did.</summary>
/// <param name="Detail">A short account, such as "HTTP 201 Created" or "Exit code 0", for the test button and the log.</param>
/// <param name="Link">
/// Where the receiver put the document, when it said so (a <c>url</c> in its JSON answer, or a Location
/// header): the log and the test offer to open it.
/// </param>
public sealed record SaveActionResult(string Detail, string? Link = null);

/// <summary>Carries out one <see cref="SaveAction"/>: starts the program, makes the HTTP call, copies the files, or sends the e-mail.</summary>
public interface ISaveActionRunner
{
    /// <summary>Runs <paramref name="action"/> for <paramref name="saved"/>, ignoring its conditions (the caller checked them).</summary>
    /// <param name="action">The action, with its secrets readable (header values and secret unprotected).</param>
    /// <param name="saved">The saved document.</param>
    /// <param name="cancellationToken">Stops waiting; a started program is ended.</param>
    /// <returns>What happened.</returns>
    /// <exception cref="Domain.DomainException">
    /// <see cref="Domain.ErrorCode.SaveActionFailed"/> when the receiver refused, or
    /// <see cref="Domain.ErrorCode.SaveActionUnavailable"/> when it could not be reached for now.
    /// </exception>
    Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken);

    /// <summary>
    /// Asks a step before saving (a program or a web address) about a document: sends <paramref name="json"/>
    /// and returns the answer, which the program writes to standard output or the server sends back.
    /// </summary>
    /// <param name="action">The step, with its secrets readable.</param>
    /// <param name="json">The question: the document's details, its text and the suggested name.</param>
    /// <param name="document">The document, for the placeholders in the arguments or the address.</param>
    /// <param name="cancellationToken">Stops waiting; a started program is ended.</param>
    /// <returns>The answer as text; JSON when the step follows the guide.</returns>
    /// <exception cref="Domain.DomainException">As for <see cref="RunAsync"/>.</exception>
    Task<string> AskAsync(SaveAction action, string json, SavedDocument document, CancellationToken cancellationToken);
}

/// <summary>Keeps the actions waiting to be tried again (see <see cref="SaveActionQueue"/>) between runs of ScanTalon.</summary>
public interface ISaveActionQueueStore
{
    /// <summary>The waiting actions; none when nothing was kept or the file cannot be read.</summary>
    IReadOnlyList<QueuedSaveAction> Load();

    /// <summary>Replaces what is kept with <paramref name="items"/>.</summary>
    void Save(IReadOnlyList<QueuedSaveAction> items);
}

/// <summary>Keeps the log of actions run (see <see cref="SaveActionLog"/>) between runs of ScanTalon.</summary>
public interface ISaveActionLogStore
{
    /// <summary>The entries kept; none when nothing was kept or the file cannot be read.</summary>
    IReadOnlyList<SaveActionLogEntry> Load();

    /// <summary>Replaces what is kept with <paramref name="entries"/>.</summary>
    void Save(IReadOnlyList<SaveActionLogEntry> entries);
}
