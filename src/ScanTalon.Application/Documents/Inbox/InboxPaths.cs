namespace ScanTalon.Application.Documents.Inbox;

/// <summary>The rules for the watched folder that do not need the disk: which folders may be watched, and which profile a subfolder means.</summary>
public static class InboxPaths
{
    /// <summary>Where the originals go once their document is saved, inside the watched folder.</summary>
    public const string ImportedFolder = "Imported";

    /// <summary>Where files that could not be read go, inside the watched folder.</summary>
    public const string FailedFolder = "Failed";

    /// <summary>
    /// True when one folder is the other or lies inside it. The watched folder and the save folder must
    /// not overlap: every saved document would arrive again and be brought in once more, without end.
    /// </summary>
    /// <param name="first">A folder.</param>
    /// <param name="second">Another folder; null or empty never overlaps.</param>
    public static bool Overlap(string first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second)) return false;
        var a = Normalize(first);
        var b = Normalize(second);
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The profile a subfolder means: the one whose name (as shown, or its key) is the subfolder's name,
    /// ignoring case. Null when there is no subfolder or no such profile: the settings in the app are used.
    /// </summary>
    /// <param name="subfolder">The subfolder's name, or null.</param>
    /// <param name="profiles">The profiles, each as (key, name shown).</param>
    /// <returns>The key of the matching profile, or null.</returns>
    public static string? ProfileFor(string? subfolder, IEnumerable<(string Key, string Name)> profiles)
    {
        if (string.IsNullOrWhiteSpace(subfolder)) return null;
        var name = subfolder.Trim();
        foreach (var (key, shown) in profiles)
            if (shown.Trim().Equals(name, StringComparison.OrdinalIgnoreCase) || key.Equals(name, StringComparison.OrdinalIgnoreCase))
                return key;
        return null;
    }

    /// <summary>
    /// True for a file the watcher should leave alone: the backup and failure folders, files that are hidden
    /// by their name, and the temporary files some devices and programs write before the real one.
    /// </summary>
    /// <param name="relativePath">The file's path relative to the watched folder.</param>
    public static bool IsIgnored(string relativePath)
    {
        var parts = relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Length > 2) return true; // only the folder itself and one level of subfolders
        if (parts.Length == 2 && (parts[0].Equals(ImportedFolder, StringComparison.OrdinalIgnoreCase) || parts[0].Equals(FailedFolder, StringComparison.OrdinalIgnoreCase)))
            return true;
        var name = parts[^1];
        return name.StartsWith('.') || name.StartsWith('~') || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".part", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The subfolder a file is in, or null when it is straight in the watched folder.</summary>
    /// <param name="relativePath">The file's path relative to the watched folder.</param>
    public static string? SubfolderOf(string relativePath)
    {
        var parts = relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 ? parts[0] : null;
    }

    private static string Normalize(string folder) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
}
