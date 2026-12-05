namespace ScanTalon.Application.Abstractions;

/// <summary>A file that has arrived in the watched folder and is complete.</summary>
/// <param name="Path">The file.</param>
/// <param name="Subfolder">
/// The name of the subfolder it arrived in, or null when it came straight into the watched folder. A
/// scanner's panel can have one network folder per shortcut ("Receipt", "Mail"), and a subfolder named
/// after a profile brings the file in with that profile.
/// </param>
public sealed record InboxFile(string Path, string? Subfolder);

/// <summary>What became of a file from the watched folder, and so where the original goes.</summary>
public enum InboxOutcome
{
    /// <summary>Brought in and saved: the original is moved to the "Imported" subfolder, as a backup.</summary>
    Imported,

    /// <summary>The file could not be read: it is moved to the "Failed" subfolder, so it is not tried again and again.</summary>
    Failed,

    /// <summary>Not handled now (no save folder, for instance): the file stays and is tried when watching starts again.</summary>
    Kept
}

/// <summary>
/// Watches a folder for scans that arrive from outside, typically from a scanner's own "Scan to network
/// folder", and hands each file over once it is completely written.
/// </summary>
/// <remarks>
/// This is the way to start a scan at the scanner when its "Scan to computer" only serves the maker's own
/// software: scanning to a shared folder is an open, long-standing function of network scanners.
/// </remarks>
public interface IFolderInbox
{
    /// <summary>
    /// Starts watching <paramref name="folder"/> and its subfolders (one level deep). Files that are
    /// already there are handed over first. Files are handed over one at a time; the next waits until
    /// <paramref name="arrived"/> has finished with the one before.
    /// </summary>
    /// <param name="folder">The folder to watch; it must exist.</param>
    /// <param name="arrived">Brings a file in and says what became of it; called on a background thread.</param>
    /// <returns>Stops watching when disposed; files not yet handed over stay in the folder for the next watch.</returns>
    IDisposable Watch(string folder, Func<InboxFile, CancellationToken, Task<InboxOutcome>> arrived);
}
