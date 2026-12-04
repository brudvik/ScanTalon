using System.Text.RegularExpressions;
using System.Xml.Linq;
using ScanTalon.Domain;

namespace ScanTalon.Tests.Repository;

/// <summary>
/// Keeps the two languages of the app complete and in step: the same keys in English and Norwegian,
/// the same placeholders, a text for every error code, and no key used that does not exist (or exists
/// but is never used). Reads the resource files and sources directly, so it needs no WPF.
/// </summary>
public partial class LocalizationTests
{
    private static readonly string Resources = Path.Combine(RepositoryFiles.Root, "src", "ScanTalon.App", "Resources");

    private static readonly IReadOnlyDictionary<string, string> English = Load("Strings.resx");
    private static readonly IReadOnlyDictionary<string, string> Norwegian = Load("Strings.nb.resx");

    [Fact]
    public void Both_languages_have_the_same_keys()
    {
        Assert.Empty(English.Keys.Except(Norwegian.Keys));
        Assert.Empty(Norwegian.Keys.Except(English.Keys));
    }

    [Fact]
    public void Both_languages_use_the_same_placeholders()
    {
        // A missing {1} in one language would silently drop information; an extra one would throw.
        var different = English
            .Where(e => !Placeholders(e.Value).SetEquals(Placeholders(Norwegian.GetValueOrDefault(e.Key, ""))))
            .Select(e => e.Key)
            .ToList();

        Assert.True(different.Count == 0, "Placeholders differ for: " + string.Join(", ", different));
    }

    [Fact]
    public void No_text_is_empty() =>
        Assert.Empty(English.Concat(Norwegian).Where(t => string.IsNullOrWhiteSpace(t.Value)).Select(t => t.Key));

    [Fact]
    public void Every_error_code_has_a_text()
    {
        var missing = Enum.GetNames<ErrorCode>().Select(c => "Error_" + c).Where(k => !English.ContainsKey(k)).ToList();

        Assert.True(missing.Count == 0, "Add to both resource files: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_key_used_in_code_and_markup_exists()
    {
        var missing = UsedKeys().Where(k => !English.ContainsKey(k)).Distinct().ToList();

        Assert.True(missing.Count == 0, "Used but not in Strings.resx: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_key_is_used()
    {
        var used = UsedKeys().ToHashSet();
        var unused = English.Keys.Where(k => !used.Contains(k) && !k.StartsWith("Error_", StringComparison.Ordinal)).ToList();

        Assert.True(unused.Count == 0, "Remove or use: " + string.Join(", ", unused));
    }

    /// <summary>
    /// Keys referred to in src: <c>{loc:Tr Key}</c> in XAML, <c>Strings.Key</c> in C#, and string
    /// literals that are keys (option texts such as <c>"Source_Platen"</c>).
    /// </summary>
    private static IEnumerable<string> UsedKeys()
    {
        foreach (var file in RepositoryFiles.Under(Path.Combine("src", "ScanTalon.App")))
        {
            var text = File.ReadAllText(file);
            if (file.EndsWith(".xaml", StringComparison.Ordinal))
            {
                foreach (Match m in XamlKey().Matches(text)) yield return m.Groups[1].Value;
            }
            else if (file.EndsWith(".cs", StringComparison.Ordinal))
            {
                foreach (Match m in CodeKey().Matches(text)) yield return m.Groups[1].Value;
                foreach (Match m in LiteralKey().Matches(text))
                {
                    if (English.ContainsKey(m.Groups[1].Value)) yield return m.Groups[1].Value;
                }
            }
        }
    }

    private static HashSet<string> Placeholders(string text) =>
        PlaceholderPattern().Matches(text).Select(m => m.Groups[1].Value).ToHashSet();

    private static Dictionary<string, string> Load(string file) =>
        XDocument.Load(Path.Combine(Resources, file)).Root!
            .Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "");

    [GeneratedRegex(@"\{loc:Tr\s+(\w+)\}")]
    private static partial Regex XamlKey();

    // Resource keys always contain an underscore, which tells them apart from members such as Strings.Culture.
    [GeneratedRegex(@"\bStrings\.([A-Z][A-Za-z]*_\w+)\b")]
    private static partial Regex CodeKey();

    [GeneratedRegex("\"([A-Z][A-Za-z]+_[A-Za-z_]+)\"")]
    private static partial Regex LiteralKey();

    [GeneratedRegex(@"\{(\d+)(?:[:,][^}]*)?\}")]
    private static partial Regex PlaceholderPattern();
}
