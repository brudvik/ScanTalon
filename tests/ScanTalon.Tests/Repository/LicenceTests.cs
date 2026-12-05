using System.Text.RegularExpressions;

namespace ScanTalon.Tests.Repository;

/// <summary>
/// Keeps the licence files in step with what the app ships: the published exe contains every package the
/// projects under <c>src</c> reference, and their licences ask for their notices to go along with it.
/// </summary>
public partial class LicenceTests
{
    [Fact]
    public void Every_package_the_app_ships_is_in_the_third_party_notices()
    {
        // Line endings follow the checkout (CRLF on Windows); entries are found by their blank lines.
        var notices = File.ReadAllText(Path.Combine(RepositoryFiles.Root, "THIRD-PARTY-NOTICES.txt")).Replace("\r\n", "\n");

        var missing = RepositoryFiles.Under("src")
            .Where(f => f.EndsWith(".csproj", StringComparison.Ordinal))
            .SelectMany(f => PackageReference().Matches(File.ReadAllText(f)).Select(m => (Name: m.Groups[1].Value, Version: m.Groups[2].Value)))
            .Distinct()
            .Where(p => !Listed(notices, p.Name, p.Version))
            .Select(p => $"{p.Name} {p.Version}")
            .ToList();

        Assert.True(missing.Count == 0,
            "Add these packages, with their licence, to THIRD-PARTY-NOTICES.txt:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void The_licence_is_in_the_repository_and_published_with_the_exe()
    {
        Assert.Contains("MIT License", File.ReadAllText(Path.Combine(RepositoryFiles.Root, "LICENSE")));
        var publish = File.ReadAllText(Path.Combine(RepositoryFiles.Root, "tools", "publish.ps1"));
        Assert.Contains("LICENSE.txt", publish);
        Assert.Contains("THIRD-PARTY-NOTICES.txt", publish);
    }

    /// <summary>
    /// True when the package is named with its version. Packages from one family (Microsoft.Extensions.*,
    /// System.*) are listed together, so a family entry ("Microsoft.Extensions.*") with the same version counts too.
    /// </summary>
    private static bool Listed(string notices, string name, string version)
    {
        var parts = name.Split('.');
        return ListedAs(notices, name, version)
               || (parts.Length > 2 && ListedAs(notices, string.Join('.', parts[..2]) + ".*", version));
    }

    /// <summary>True when an entry naming <paramref name="name"/> also gives <paramref name="version"/> (an entry ends at a blank line).</summary>
    private static bool ListedAs(string notices, string name, string version)
    {
        for (var at = notices.IndexOf(name, StringComparison.Ordinal); at >= 0; at = notices.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            var end = notices.IndexOf("\n\n", at, StringComparison.Ordinal);
            if (notices[at..(end < 0 ? notices.Length : end)].Contains("Version " + version, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    [GeneratedRegex(""""<PackageReference\s+Include="([^"]+)"\s+Version="([^"]+)"""")]
    private static partial Regex PackageReference();
}
