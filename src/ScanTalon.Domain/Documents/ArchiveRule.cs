using System.IO;

namespace ScanTalon.Domain.Documents;

/// <summary>Where documents of a kind or from a sender are filed.</summary>
/// <param name="When">
/// Text to look for in the document's kind and sender, ignoring case: "Faktura", "Example AS",
/// or "Faktura Example" for invoices from that sender only.
/// </param>
/// <param name="Folder">
/// The folder: relative to the save folder ("Regnskap\{year}") or a full path. May hold
/// <c>{sender}</c>, <c>{kind}</c>, <c>{year}</c> and <c>{month}</c>.
/// </param>
/// <param name="Learned">
/// Made by ScanTalon when the user saved a document from this sender in a folder of their own choice,
/// rather than written by the user. Learned rules come after the user's own and match the sender exactly.
/// </param>
public sealed record ArchiveRule(string When, string Folder, bool Learned = false);

/// <summary>
/// Picks the folder a document is filed in from the archive rules: the first of the user's own rules
/// whose text appears in the document's kind and sender, else a rule learned for its sender.
/// </summary>
public static class ArchiveRules
{
    /// <summary>The placeholders a rule's folder may hold.</summary>
    public static IReadOnlyList<string> Placeholders { get; } = ["{sender}", "{kind}", "{year}", "{month}"];

    /// <summary>The rule for a document, or null when none applies.</summary>
    /// <param name="rules">The rules, the user's own in their order.</param>
    /// <param name="kind">The kind of document ("Faktura"), or null.</param>
    /// <param name="sender">The sender, or null.</param>
    public static ArchiveRule? Find(IEnumerable<ArchiveRule> rules, string? kind, string? sender)
    {
        var list = rules.Where(r => !string.IsNullOrWhiteSpace(r.When) && !string.IsNullOrWhiteSpace(r.Folder)).ToList();
        var about = Normalize($"{kind} {sender}");
        if (about.Length == 0) return null;
        return list.Where(r => !r.Learned).FirstOrDefault(r => about.Contains(Normalize(r.When), StringComparison.Ordinal))
               ?? (sender is null ? null : list.Where(r => r.Learned).FirstOrDefault(r => Normalize(r.When) == Normalize(sender)));
    }

    /// <summary>
    /// The full path of the folder of <paramref name="rule"/>, with its placeholders filled in and every
    /// part made a valid folder name.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="baseFolder">The save folder, which a relative folder is inside.</param>
    /// <param name="kind">The kind of document, for <c>{kind}</c>; an empty part is left out.</param>
    /// <param name="sender">The sender, for <c>{sender}</c>.</param>
    /// <param name="date">The document's date (or today), for <c>{year}</c> and <c>{month}</c>.</param>
    public static string FolderFor(ArchiveRule rule, string baseFolder, string? kind, string? sender, DateOnly date)
    {
        var filled = rule.Folder
            .Replace("{sender}", sender ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{kind}", kind ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{year}", date.Year.ToString("0000"), StringComparison.OrdinalIgnoreCase)
            .Replace("{month}", date.Month.ToString("00"), StringComparison.OrdinalIgnoreCase);

        // A drive ("D:\Arkiv") or a network share ("\\server\share") is kept; every other part is cleaned.
        var root = Path.GetPathRoot(filled) ?? "";
        var parts = filled[root.Length..]
            .Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Select(FileNameTemplate.Clean)
            .Where(p => p.Length > 0 && p != "_");
        var relative = Path.Combine([.. parts]);
        return root.Length > 0 ? Path.Combine(root, relative) : Path.Combine(baseFolder, relative);
    }

    /// <summary>
    /// The rules after the user saved a document from <paramref name="sender"/> in <paramref name="folder"/>:
    /// a learned rule for the sender is added or moved there, unless the user's own rules already file it
    /// there. Saving in the save folder itself forgets the learned rule, as that is where it would go anyway.
    /// </summary>
    /// <param name="rules">The rules now.</param>
    /// <param name="sender">The document's sender; nothing is learned without one.</param>
    /// <param name="kind">The document's kind, to see whether the user's own rules decide already.</param>
    /// <param name="folder">The folder the user chose.</param>
    /// <param name="baseFolder">The save folder.</param>
    /// <returns>The new list, or the same list when nothing changes.</returns>
    public static IReadOnlyList<ArchiveRule> Learn(IReadOnlyList<ArchiveRule> rules, string? sender, string? kind, string folder, string baseFolder)
    {
        if (string.IsNullOrWhiteSpace(sender)) return rules;
        var own = Find(rules.Where(r => !r.Learned), kind, sender);
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (own is not null && SamePath(FolderFor(own, baseFolder, kind, sender, today), folder)) return rules;

        var rest = rules.Where(r => !(r.Learned && Normalize(r.When) == Normalize(sender))).ToList();
        if (own is null && !SamePath(folder, baseFolder)) rest.Add(new ArchiveRule(sender.Trim(), Relative(folder, baseFolder), Learned: true));
        return rest.Count == rules.Count && rest.SequenceEqual(rules) ? rules : rest;
    }

    /// <summary>The folder relative to the save folder when it is inside it, so the rule moves along with the save folder.</summary>
    private static string Relative(string folder, string baseFolder)
    {
        var relative = Path.GetRelativePath(baseFolder, folder);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? folder : relative;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>Lower case with single spaces, so "Example  AS" and "example as" match.</summary>
    private static string Normalize(string text) =>
        string.Join(' ', text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
