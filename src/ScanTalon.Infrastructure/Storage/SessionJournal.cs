using System.Text.Json;
using ScanTalon.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Storage;

/// <summary>
/// The recovery journal: <c>journal.json</c> in this instance's page folder, listing the pages by
/// image file name, resolution and rotation.
/// </summary>
/// <remarks>
/// File names rather than full paths are stored, so a folder can be adopted by moving its images. The
/// journal is written to a temporary file and moved into place, so a crash while writing leaves the
/// previous list, never half a file. An empty document deletes the journal, so its folder is removed
/// as usual on the next start.
/// </remarks>
internal sealed class SessionJournal(DiskPageStore store, ILogger<SessionJournal> logger) : ISessionJournal
{
    /// <summary>A page in the file.</summary>
    private sealed record Entry(string File, int Resolution, int Rotation);

    private readonly Lock _gate = new();

    /// <inheritdoc />
    public void Write(IReadOnlyList<JournalPage> pages)
    {
        var path = Path.Combine(store.Folder, DiskPageStore.JournalFileName);
        lock (_gate)
        {
            try
            {
                if (pages.Count == 0)
                {
                    File.Delete(path);
                    return;
                }
                var entries = pages.Select(p => new Entry(Path.GetFileName(p.ImagePath), p.Resolution, p.Rotation)).ToList();
                File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(entries));
                File.Move(path + ".tmp", path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Recovery is a safety net; failing to write it must never stop the work.
                logger.LogWarning(ex, "Could not write the recovery journal");
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RecoverableSession> FindRecoverable()
    {
        var sessions = new List<RecoverableSession>();
        foreach (var folder in Directory.EnumerateDirectories(store.Root))
        {
            if (string.Equals(Path.GetFullPath(folder), store.Folder, StringComparison.OrdinalIgnoreCase) || DiskPageStore.IsLive(folder)) continue;
            var journal = Path.Combine(folder, DiskPageStore.JournalFileName);
            if (!File.Exists(journal)) continue;
            var count = Read(folder).Count(e => File.Exists(Path.Combine(folder, e.File)));
            if (count == 0) Discard(Path.GetFileName(folder));
            else sessions.Add(new RecoverableSession(Path.GetFileName(folder), count, File.GetLastWriteTime(journal)));
        }
        return sessions.OrderByDescending(s => s.LastChanged).ToList();
    }

    /// <inheritdoc />
    public IReadOnlyList<JournalPage> Adopt(string id)
    {
        var folder = FolderOf(id);
        var pages = new List<JournalPage>();
        foreach (var entry in Read(folder))
        {
            var source = Path.Combine(folder, entry.File);
            if (!File.Exists(source)) continue;
            var target = store.NewPath();
            File.Move(source, target);
            pages.Add(new JournalPage(target, entry.Resolution, entry.Rotation));
        }
        Discard(id);
        return pages;
    }

    /// <inheritdoc />
    public void Discard(string id)
    {
        try
        {
            Directory.Delete(FolderOf(id), recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "Could not remove the left-behind session {Id}", id);
        }
    }

    /// <summary>The folder of a left-behind session; the id is a folder name, never a path.</summary>
    private string FolderOf(string id)
    {
        if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains(".."))
            throw new ArgumentException("Not a session id.", nameof(id));
        return Path.Combine(store.Root, id);
    }

    private IReadOnlyList<Entry> Read(string folder)
    {
        try
        {
            var entries = JsonSerializer.Deserialize<List<Entry?>>(File.ReadAllText(Path.Combine(folder, DiskPageStore.JournalFileName))) ?? [];
            // A damaged entry (no file name, or a path instead of a name) is skipped rather than failing the start-up.
            return entries.OfType<Entry>()
                .Where(e => !string.IsNullOrEmpty(e.File) && e.File == Path.GetFileName(e.File))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(ex, "Could not read the recovery journal in {Folder}", folder);
            return [];
        }
    }
}
