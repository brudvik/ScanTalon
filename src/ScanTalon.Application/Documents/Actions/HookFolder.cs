namespace ScanTalon.Application.Documents.Actions;

/// <summary>
/// Checks the <c>folder</c> a step before saving answered (see <see cref="SaveHookAnswer.Folder"/>) before a
/// file is written there.
/// </summary>
/// <remarks>
/// The answer may come from a web service, or from a script that builds it from recognised text, so it is
/// not trusted as a path. Accepted are a folder under the save folder (<c>Accounts\2026</c>), which may not
/// climb out of it with <c>..</c>, and a full path on a drive letter (<c>D:\Accounts</c>), which the user's
/// own step chose. Refused are network paths (<c>\\server\share</c>) and device paths (<c>\\?\</c>,
/// <c>\\.\</c>): merely looking one up makes Windows connect to that server and offer the user's sign-in
/// to it, and the document would be written there. Also refused are a path from the root of the current
/// drive (<c>\x</c>) and one relative to a drive's own current folder (<c>C:x</c>), which mean
/// different places at different times. A refused folder leaves the file where it would have gone.
/// </remarks>
public static class HookFolder
{
    /// <summary>The full path of the folder <paramref name="given"/> names, or null when it cannot be used.</summary>
    /// <param name="given">The answer's folder.</param>
    /// <param name="saveFolder">The save folder, which a relative folder is under.</param>
    public static string? Resolve(string given, string saveFolder)
    {
        var folder = given.Trim().Replace('/', '\\');
        if (folder.Length == 0 || folder.StartsWith('\\')) return null;
        try
        {
            if (Path.IsPathRooted(folder))
            {
                // Rooted without a leading backslash: only "X:\..." is a full path; "X:folder" is not.
                return folder.Length >= 3 && char.IsAsciiLetter(folder[0]) && folder[1] == ':' && folder[2] == '\\'
                    ? Path.GetFullPath(folder)
                    : null;
            }
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(saveFolder));
            var full = Path.GetFullPath(Path.Combine(root, folder));
            return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
