using ScanTalon.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Storage;

/// <summary>
/// Stores scanned images in a folder of their own per running app, under
/// %LOCALAPPDATA%\ScanTalon\Pages. Leftovers from earlier runs are removed on start.
/// </summary>
/// <remarks>
/// <para>
/// Pages live on disk rather than in memory because a long feeder job at 600 dpi easily reaches
/// hundreds of megabytes. The files are working copies only: the user's result is the exported PDF.
/// </para>
/// <para>
/// Each instance works in its own subfolder and keeps a lock file in it open for as long as it runs.
/// On start, every other subfolder whose lock file can be opened belongs to an instance that has
/// ended (or crashed) and is deleted; a folder whose lock file is held belongs to a second window
/// that is still running and is left alone. Without this, starting the app twice would delete the
/// first window's pages. A stale folder with a recovery journal (see <see cref="SessionJournal"/>) is
/// kept until the user has chosen to restore or discard its pages.
/// </para>
/// </remarks>
internal sealed class DiskPageStore : IPageStore, IDisposable
{
    /// <summary>Name of the file that marks a folder as in use while its instance runs.</summary>
    private const string LockFileName = "instance.lock";

    /// <summary>Name of the list of pages written for recovery after a crash.</summary>
    internal const string JournalFileName = "journal.json";

    /// <summary>This instance's folder; nothing outside it is ever deleted by <see cref="Delete"/>.</summary>
    private readonly string _folder;

    /// <summary>The open lock file; closing it (on dispose or process exit) releases the folder.</summary>
    private readonly FileStream _lock;

    private readonly ILogger<DiskPageStore> _logger;

    /// <summary>Creates the store under the default root, %LOCALAPPDATA%\ScanTalon\Pages.</summary>
    /// <param name="logger">Logs files that could not be deleted.</param>
    public DiskPageStore(ILogger<DiskPageStore> logger)
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanTalon", "Pages"), logger)
    {
    }

    /// <summary>Creates the store under <paramref name="root"/> (tests use a temporary folder) and removes stale folders there.</summary>
    /// <param name="root">The folder that holds one subfolder per instance; created if missing.</param>
    /// <param name="logger">Logs files that could not be deleted.</param>
    internal DiskPageStore(string root, ILogger<DiskPageStore> logger)
    {
        _logger = logger;
        Directory.CreateDirectory(root);
        RemoveStale(root);

        _folder = Path.GetFullPath(Path.Combine(root, Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(_folder);
        _lock = new FileStream(Path.Combine(_folder, LockFileName), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            bufferSize: 1, FileOptions.DeleteOnClose);
    }

    /// <summary>The folder this instance writes to.</summary>
    internal string Folder => _folder;

    /// <summary>The folder holding every instance's folder.</summary>
    internal string Root => Path.GetDirectoryName(_folder)!;

    /// <summary>Whether <paramref name="folder"/> belongs to a running instance (its own included).</summary>
    internal static bool IsLive(string folder) => IsInUse(folder);

    /// <summary>Writes the image bytes to a new file in the store.</summary>
    /// <param name="image">The image, as received from the scanner (JPEG).</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The full path of the new file.</returns>
    public async Task<string> SaveAsync(byte[] image, CancellationToken cancellationToken)
    {
        var path = NewPath();
        await File.WriteAllBytesAsync(path, image, cancellationToken);
        return path;
    }

    /// <summary>A fresh, unused path in the store (a GUID file name) for an image someone else writes, e.g. a straightened copy.</summary>
    /// <returns>The full path; the file does not exist yet.</returns>
    public string NewPath() => Path.Combine(_folder, $"{Guid.NewGuid():N}.jpg");

    /// <summary>Deletes an image if it lies in this instance's folder; other paths are ignored, and failures are only logged.</summary>
    /// <param name="imagePath">The image to delete.</param>
    public void Delete(string imagePath)
    {
        // Only ever delete our own files. Windows paths are case-insensitive, so compare them that way.
        var directory = Path.GetDirectoryName(Path.GetFullPath(imagePath));
        if (string.Equals(directory, _folder, StringComparison.OrdinalIgnoreCase)) TryDelete(imagePath);
    }

    /// <summary>Releases the folder and removes it with whatever images are left (a locked one stays until the next start).</summary>
    public void Dispose()
    {
        _lock.Dispose();
        // The journal goes first: if an image is locked and the folder stays, it must not be offered for recovery.
        TryDelete(Path.Combine(_folder, JournalFileName));
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not remove {Folder}; it is cleaned up on the next start", _folder);
        }
    }

    /// <summary>Deletes the folders of instances that are no longer running, and loose files from older versions.</summary>
    private void RemoveStale(string root)
    {
        // Versions before per-instance folders kept their images directly in the root.
        foreach (var file in Directory.EnumerateFiles(root)) TryDelete(file);

        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            if (IsInUse(folder) || File.Exists(Path.Combine(folder, JournalFileName))) continue;
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogDebug(ex, "Could not remove {Folder}", folder);
            }
        }
    }

    /// <summary>Whether another running instance holds the lock file in <paramref name="folder"/>.</summary>
    private static bool IsInUse(string folder)
    {
        var lockFile = Path.Combine(folder, LockFileName);
        if (!File.Exists(lockFile)) return false;
        try
        {
            using var probe = new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true; // sharing violation: its owner is alive
        }
    }

    /// <summary>Deletes a file, logging instead of throwing when it is locked or not accessible.</summary>
    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Usually the image is still shown in the UI; it is removed on the next start instead.
            _logger.LogDebug(ex, "Could not delete {Path}", path);
        }
    }
}
