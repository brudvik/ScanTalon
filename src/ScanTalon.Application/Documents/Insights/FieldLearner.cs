using System.Globalization;
using System.Text.RegularExpressions;
using ScanTalon.Application.Documents.Naming;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Documents.Insights;

/// <summary>
/// Finds the label a sender writes next to a number, from a value the user corrected: the words before
/// the value on its line, or else the line above it (a table header). The label is kept only if reading
/// the page with it gives the corrected value back, so a learned label never makes the next reading worse.
/// </summary>
internal static partial class FieldLearner
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The label for <paramref name="value"/> on these lines, or null when none reads it back.</summary>
    /// <param name="lines">The page's lines.</param>
    /// <param name="field">The number corrected.</param>
    /// <param name="value">The corrected value in the fixed form of <see cref="InsightValues"/>.</param>
    public static string? LabelFor(IReadOnlyList<TextLine> lines, InsightField field, string value)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Text;
            if (!Holds(field, line, value)) continue;
            foreach (var label in new[] { Before(line, field, value), i > 0 ? Clean(lines[i - 1].Text) : null })
                if (label is not null && Read(field, lines, [label]) == value) return label;
        }
        return null;
    }

    /// <summary>The value of <paramref name="field"/> next to <paramref name="labels"/>, in the fixed form.</summary>
    internal static string? Read(InsightField field, IReadOnlyList<TextLine> lines, IReadOnlyList<string> labels) => field switch
    {
        InsightField.Amount => FieldReader.Amount(lines, labels)?.ToString("0.00", Invariant),
        InsightField.DueDate => FieldReader.DueDate(lines, labels)?.ToString("yyyy-MM-dd", Invariant),
        InsightField.Date => FieldReader.Date(lines, labels)?.ToString("yyyy-MM-dd", Invariant),
        InsightField.Account => FieldReader.Account(lines, labels),
        InsightField.Kid => FieldReader.Kid(lines, labels),
        InsightField.InvoiceNumber => FieldReader.InvoiceNumber(lines, labels),
        InsightField.OrganisationNumber => FieldReader.OrganisationNumber(lines, labels),
        _ => null
    };

    /// <summary>Whether <paramref name="line"/> holds <paramref name="value"/>, however it is written there.</summary>
    private static bool Holds(InsightField field, string line, string value) => field switch
    {
        InsightField.Amount => FieldReader.Amounts(line, needsMarker: false).Any(a => a.ToString("0.00", Invariant) == value),
        InsightField.DueDate or InsightField.Date => DocumentFacts.FindDates(line).Any(d => d.ToString("yyyy-MM-dd", Invariant) == value),
        InsightField.InvoiceNumber => line.Contains(value, StringComparison.OrdinalIgnoreCase),
        _ => new string(line.Where(char.IsAsciiDigit).ToArray()).Contains(new string(value.Where(char.IsAsciiDigit).ToArray()), StringComparison.Ordinal)
    };

    /// <summary>The words before the value on its line.</summary>
    private static string? Before(string line, InsightField field, string value)
    {
        var at = field == InsightField.InvoiceNumber
            ? line.IndexOf(value, StringComparison.OrdinalIgnoreCase)
            : line.ToList().FindIndex(char.IsAsciiDigit);
        return at > 0 ? Clean(line[..at]) : null;
    }

    /// <summary>
    /// A label as it is matched: lower case, without digits, a currency word or punctuation at its ends;
    /// null when fewer than three letters are left.
    /// </summary>
    internal static string? Clean(string text)
    {
        var label = Spaces().Replace(Digits().Replace(text.ToLowerInvariant(), " "), " ").Trim(' ', ':', '.', ',', '-', '–', '/', '(', ')');
        label = Currency().Replace(label, "").Trim(' ', ':', '.', ',', '-', '–', '/', '(', ')');
        if (label.Length > 40)
        {
            var cut = label.LastIndexOf(' ', 40);
            label = (cut > 0 ? label[..cut] : label[..40]).Trim();
        }
        return label.Count(char.IsLetter) >= 3 ? label : null;
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>"kr" or "NOK" at the end of a label, which belongs to the amount, not the label.</summary>
    [GeneratedRegex(@"\b(kr|nok)$")]
    private static partial Regex Currency();
}
