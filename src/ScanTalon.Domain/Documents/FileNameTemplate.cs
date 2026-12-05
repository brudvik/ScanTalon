using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ScanTalon.Domain.Documents;

/// <summary>What a file name pattern can be filled with.</summary>
/// <param name="Now">When the document is saved: <c>{date}</c> and <c>{time}</c>.</param>
/// <param name="DocumentDate">A date found in the document's text, such as an invoice date: <c>{docdate}</c> (today when none was found).</param>
/// <param name="Title">A title found in the document's text, such as "Invoice Acme Ltd": <c>{title}</c>.</param>
/// <param name="Part">The number of the file when a stack is split into several: <c>{n}</c>.</param>
/// <param name="Profile">The name of the scan profile in use: <c>{profile}</c>.</param>
public sealed record FileNameValues(DateTime Now, DateOnly? DocumentDate = null, string? Title = null, int Part = 1, string? Profile = null);

/// <summary>
/// Builds file names from a pattern such as <c>{docdate} {title}</c>, giving names like
/// "2026-12-05 Invoice Acme Ltd". The placeholders are the same in every language.
/// </summary>
/// <remarks>
/// Dates are written as <c>yyyy-MM-dd</c>, so files sort by date in every folder view and the name
/// means the same in every country. Characters Windows does not allow in file names are replaced by
/// spaces, and the result is never empty: it falls back to a plain title.
/// </remarks>
public static partial class FileNameTemplate
{
    /// <summary>The pattern the app starts with: the document's own date and its title.</summary>
    public const string Default = "{docdate} {title}";

    /// <summary>Longest name built, without extension; well inside Windows' path limits, and still readable.</summary>
    public const int MaxLength = 100;

    /// <summary>Every placeholder, for the help text.</summary>
    public static IReadOnlyList<string> Placeholders { get; } = ["{date}", "{time}", "{docdate}", "{title}", "{n}", "{profile}"];

    /// <summary>True when the pattern uses something only the document's text can give (<c>{title}</c> or <c>{docdate}</c>).</summary>
    /// <param name="pattern">The pattern.</param>
    public static bool NeedsText(string? pattern) =>
        pattern is not null && (pattern.Contains("{title}", StringComparison.OrdinalIgnoreCase) || pattern.Contains("{docdate}", StringComparison.OrdinalIgnoreCase));

    /// <summary>Fills in the pattern and makes the result a valid file name (without extension).</summary>
    /// <param name="pattern">The pattern; empty or null uses <see cref="Default"/>.</param>
    /// <param name="values">What to fill in.</param>
    /// <param name="fallbackTitle">
    /// Used for <c>{title}</c> when no title was found, and as the whole name if the result would be
    /// empty; in the user's language (e.g. "Scan"), so it comes from the caller.
    /// </param>
    /// <returns>The file name without extension.</returns>
    public static string Build(string? pattern, FileNameValues values, string fallbackTitle)
    {
        if (string.IsNullOrWhiteSpace(pattern)) pattern = Default;
        var date = values.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var filled = Placeholder().Replace(pattern, match => match.Groups[1].Value.ToLowerInvariant() switch
        {
            "date" => date,
            "time" => values.Now.ToString("HHmm", CultureInfo.InvariantCulture),
            "docdate" => values.DocumentDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? date,
            "title" => string.IsNullOrWhiteSpace(values.Title) ? fallbackTitle : values.Title,
            "n" => values.Part.ToString(CultureInfo.InvariantCulture),
            "profile" => values.Profile ?? "",
            _ => match.Value // an unknown placeholder is kept, so a typo shows up in the name
        });

        var name = Clean(filled);
        return name.Length > 0 ? name : Clean(fallbackTitle);
    }

    /// <summary>Replaces characters Windows forbids, collapses spaces, trims dots and spaces, and shortens to <see cref="MaxLength"/>.</summary>
    /// <param name="name">The raw name.</param>
    /// <returns>A name Windows accepts (possibly empty).</returns>
    public static string Clean(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (var c in name) builder.Append(invalid.Contains(c) || char.IsControl(c) ? ' ' : c);
        var cleaned = Spaces().Replace(builder.ToString(), " ").Trim(' ', '.');
        if (cleaned.Length > MaxLength) cleaned = cleaned[..MaxLength].TrimEnd(' ', '.');
        // Names Windows reserves for devices cannot be used as file names, with or without extension.
        return ReservedName().IsMatch(cleaned) ? "_" + cleaned : cleaned;
    }

    [GeneratedRegex(@"\{([a-zA-Z]+)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)$", RegexOptions.IgnoreCase)]
    private static partial Regex ReservedName();
}
