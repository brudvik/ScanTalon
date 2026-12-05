using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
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
/// by name when it is tried again, so its token stays only in the settings, encrypted. The file is written
/// to a temporary name and then moved over the old one, so a crash while writing never loses the queue.
/// </remarks>
internal sealed class SaveActionQueueStore : ISaveActionQueueStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly string _path;
    private readonly ILogger<SaveActionQueueStore> _logger;

    /// <summary>Uses the file in the app's data folder.</summary>
    public SaveActionQueueStore(ILogger<SaveActionQueueStore> logger)
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanTalon", "action-queue.json"), logger)
    {
    }

    /// <summary>Uses <paramref name="path"/>; for tests.</summary>
    internal SaveActionQueueStore(string path, ILogger<SaveActionQueueStore> logger) => (_path, _logger) = (path, logger);

    /// <inheritdoc />
    public IReadOnlyList<QueuedSaveAction> Load()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<List<QueuedSaveAction>>(File.ReadAllText(_path), Options) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Could not read the waiting actions in {Path}; starting with none", _path);
            return [];
        }
    }

    /// <inheritdoc />
    public void Save(IReadOnlyList<QueuedSaveAction> items)
    {
        try
        {
            if (items.Count == 0)
            {
                File.Delete(_path);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(items, Options));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The queue still works for this run; only surviving a restart is lost.
            _logger.LogWarning(ex, "Could not keep the waiting actions in {Path}", _path);
        }
    }
}
