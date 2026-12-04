namespace ScanTalon.Tests.Repository;

/// <summary>Finds the repository's own files, for tests that check rules about the source tree.</summary>
internal static class RepositoryFiles
{
    /// <summary>Folders that hold build output, tools' state or test data rather than source.</summary>
    private static readonly string[] Ignored = ["bin", "obj", ".git", ".vs", ".idea", "Fixtures", "TestResults"];

    /// <summary>The repository root: the folder with ScanTalon.slnx, found upwards from the test binaries.</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>Every source file under <paramref name="relativeFolder"/> (empty for the whole repository).</summary>
    public static IEnumerable<string> Under(string relativeFolder) =>
        Walk(Path.Combine(Root, relativeFolder));

    /// <summary>The path relative to the repository root, with forward slashes, for readable test messages.</summary>
    public static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static IEnumerable<string> Walk(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder)) yield return file;
        foreach (var sub in Directory.EnumerateDirectories(folder))
        {
            if (Ignored.Contains(Path.GetFileName(sub), StringComparer.OrdinalIgnoreCase)) continue;
            foreach (var file in Walk(sub)) yield return file;
        }
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ScanTalon.slnx"))) return dir.FullName;
        }
        throw new InvalidOperationException("Found no ScanTalon.slnx above " + AppContext.BaseDirectory);
    }
}
