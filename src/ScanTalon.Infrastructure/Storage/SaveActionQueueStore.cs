using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Storage;

/// <summary>
/// Keeps the actions after saving that wait to be tried again in <c>%LOCALAPPDATA%\ScanTalon\action-queue.json</c>,
/// so an upload that could not reach its server is still made after ScanTalon or Windows was restarted.
/// </summary>
/// <remarks>
/// The file holds the documents' paths and details, never the actions themselves: an action is looked up
/// by name when it is tried again, so its token stays only in the settings, encrypted.
/// </remarks>
internal sealed class SaveActionQueueStore : ISaveActionQueueStore
{
    private readonly JsonListFile<QueuedSaveAction> _file;

    /// <summary>Uses the file in the app's data folder.</summary>
    public SaveActionQueueStore(ILogger<SaveActionQueueStore> logger)
        : this(JsonListFile<QueuedSaveAction>.InAppData("action-queue.json"), logger)
    {
    }

    /// <summary>Uses <paramref name="path"/>; for tests.</summary>
    internal SaveActionQueueStore(string path, ILogger<SaveActionQueueStore> logger) => _file = new(path, logger);

    /// <inheritdoc />
    public IReadOnlyList<QueuedSaveAction> Load() => _file.Load();

    /// <inheritdoc />
    public void Save(IReadOnlyList<QueuedSaveAction> items) => _file.Save(items);
}

/// <summary>
/// Keeps the log of actions run in <c>%LOCALAPPDATA%\ScanTalon\action-log.json</c>: the documents' paths,
/// details and what the receivers answered; never the actions' secrets.
/// </summary>
internal sealed class SaveActionLogStore : ISaveActionLogStore
{
    private readonly JsonListFile<SaveActionLogEntry> _file;

    /// <summary>Uses the file in the app's data folder.</summary>
    public SaveActionLogStore(ILogger<SaveActionLogStore> logger)
        : this(JsonListFile<SaveActionLogEntry>.InAppData("action-log.json"), logger)
    {
    }

    /// <summary>Uses <paramref name="path"/>; for tests.</summary>
    internal SaveActionLogStore(string path, ILogger<SaveActionLogStore> logger) => _file = new(path, logger);

    /// <inheritdoc />
    public IReadOnlyList<SaveActionLogEntry> Load() => _file.Load();

    /// <inheritdoc />
    public void Save(IReadOnlyList<SaveActionLogEntry> entries) => _file.Save(entries);
}
