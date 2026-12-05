using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Storage;

/// <summary>
/// A list kept as a JSON file in the app's data folder (the queue and the log of the actions after
/// saving). Written to a temporary name and moved over the old file, so a crash while writing never loses
/// the list; a file that cannot be read gives an empty list rather than an error.
/// </summary>
/// <typeparam name="T">The items.</typeparam>
internal sealed class JsonListFile<T>(string path, ILogger logger)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>The file in <c>%LOCALAPPDATA%\ScanTalon</c> named <paramref name="name"/>.</summary>
    public static string InAppData(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanTalon", name);

    /// <summary>The items; none when there is no file or it cannot be read.</summary>
    public IReadOnlyList<T> Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<T>>(File.ReadAllText(path), Options) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            logger.LogWarning(ex, "Could not read {Path}; starting with none", path);
            return [];
        }
    }

    /// <summary>Replaces the file with <paramref name="items"/>; an empty list removes it.</summary>
    public void Save(IReadOnlyList<T> items)
    {
        try
        {
            if (items.Count == 0)
            {
                File.Delete(path);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(items, Options));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The list still works for this run; only surviving a restart is lost.
            logger.LogWarning(ex, "Could not write {Path}", path);
        }
    }
}
