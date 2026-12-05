using System.Globalization;
using System.Text.RegularExpressions;
using ScanTalon.Application.Documents.Naming;

namespace ScanTalon.Application.Documents.Insights;

/// <summary>
/// Picks the numbers a person needs to pay an invoice out of the recognized lines of a page: the sum to
/// pay, the due date, the KID, the account, the invoice number and the sender's organisation number.
/// </summary>
/// <remarks>
/// <para>
/// A value is looked for on the line of its label ("Til betaling", "KID", see <see cref="DocumentWords"/>),
/// and on the line below when the label line has none, as invoices often put labels above their values in
/// a table. Numbers with check digits (KID, account, organisation number) must pass them (see
/// <see cref="NumberChecks"/>), so a phone number is never offered as an account.
/// </para>
/// <para>
/// The sum: a "to pay" label wins; otherwise the largest sum labelled "sum" or "total" (a receipt lists
/// part sums before the total); otherwise the largest amount written with "kr" or "NOK". Dates are taken
/// out of a line before amounts are looked for in it, so "15.12.2026" is not read as 15.12.
/// </para>
/// </remarks>
internal static partial class FieldReader
{
    /// <summary>The sum to pay, or null.</summary>
    /// <param name="lines">The page's lines.</param>
    /// <param name="labels">Only next to these labels (learned for the sender); null for the general rules.</param>
    public static decimal? Amount(IReadOnlyList<TextLine> lines, IReadOnlyList<string>? labels = null)
    {
        static decimal? On(string line) => Amounts(line, needsMarker: false).LastOrDefault();
        if (labels is not null) return Labelled(lines, labels, On) is { } learned and > 0 ? learned : null;

        var words = DocumentWords.Instance;
        var due = Labelled(lines, words.AmountDueLabels, On);
        if (due is { } dueAmount and > 0) return dueAmount;

        var labelled = LabelledAll(lines, words.AmountLabels, On).Where(a => a > 0).ToList();
        if (labelled.Count > 0) return labelled.Max();

        var marked = lines.SelectMany(l => Amounts(l.Text, needsMarker: true)).ToList();
        return marked.Count > 0 ? marked.Max() : null;
    }

    /// <summary>The due date, or null.</summary>
    /// <inheritdoc cref="Amount" path="/param" />
    public static DateOnly? DueDate(IReadOnlyList<TextLine> lines, IReadOnlyList<string>? labels = null) =>
        Labelled(lines, labels ?? DocumentWords.Instance.DueLabels, FirstDate);

    /// <summary>The date next to one of <paramref name="labels"/>, or null; the general document date is <see cref="DocumentFacts.FindDate"/>.</summary>
    /// <inheritdoc cref="Amount" path="/param" />
    public static DateOnly? Date(IReadOnlyList<TextLine> lines, IReadOnlyList<string> labels) => Labelled(lines, labels, FirstDate);

    /// <summary>The KID, digits only (and a final "-" for MOD11 check digit 10), or null.</summary>
    /// <inheritdoc cref="Amount" path="/param" />
    public static string? Kid(IReadOnlyList<TextLine> lines, IReadOnlyList<string>? labels = null) =>
        Labelled(lines, labels ?? DocumentWords.Instance.KidLabels, line =>
            DigitRun().Matches(line).Select(m => Digits(m.Value)).FirstOrDefault(NumberChecks.IsKid));

    /// <summary>The bank account as "1234.56.78903", or null. A labelled account wins; any valid one otherwise.</summary>
    /// <inheritdoc cref="Amount" path="/param" />
    public static string? Account(IReadOnlyList<TextLine> lines, IReadOnlyList<string>? labels = null)
    {
        static string? Find(string line) => AccountNumber().Matches(line).Select(m => Digits(m.Value))
            .Where(NumberChecks.IsAccount).Select(d => $"{d[..4]}.{d[4..6]}.{d[6..]}").FirstOrDefault();
        if (labels is not null) return Labelled(lines, labels, Find);
        return Labelled(lines, DocumentWords.Instance.AccountLabels, Find) ?? lines.Select(l => Find(l.Text)).FirstOrDefault(a => a is not null);
    }

    /// <summary>The invoice number as written, or null.</summary>
    /// <inheritdoc cref="Amount" path="/param" />
    public static string? InvoiceNumber(IReadOnlyList<TextLine> lines, IReadOnlyList<string>? labels = null)
    {
        var used = labels ?? DocumentWords.Instance.InvoiceNumberLabels;
        return Labelled(lines, used, line =>
        {
            var lower = line.ToLowerInvariant();
            var label = used.Where(l => DocumentFacts.ContainsWord(lower, l)).MaxBy(l => l.Length);
            var after = label is null ? line : line[(lower.IndexOf(label, StringComparison.Ordinal) + label.Length)..];
            return Reference().Matches(after).Select(m => m.Value).FirstOrDefault(v => v.Any(char.IsAsciiDigit));
        });
    }

    /// <summary>The sender's organisation number as "987 654 321", or null; only next to a label.</summary>
    /// <inheritdoc cref="Amount" path="/param" />
    public static string? OrganisationNumber(IReadOnlyList<TextLine> lines, IReadOnlyList<string>? labels = null) =>
        Labelled(lines, labels ?? DocumentWords.Instance.OrganisationLabels, line =>
            OrganisationDigits().Matches(line).Select(m => Digits(m.Value)).Where(NumberChecks.IsOrganisationNumber)
                .Select(d => $"{d[..3]} {d[3..6]} {d[6..]}").FirstOrDefault());

    private static DateOnly? FirstDate(string line) => DocumentFacts.FindDates(line).Select(d => (DateOnly?)d).FirstOrDefault();

    /// <summary>The value on the first labelled line that has one, looking at the line below too.</summary>
    private static T? Labelled<T>(IReadOnlyList<TextLine> lines, IReadOnlyList<string> labels, Func<string, T?> find) =>
        LabelledAll(lines, labels, find).FirstOrDefault();

    /// <summary>The values of every labelled line, each from its own line or else from the line below.</summary>
    private static IEnumerable<T> LabelledAll<T>(IReadOnlyList<TextLine> lines, IReadOnlyList<string> labels, Func<string, T?> find)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var lower = lines[i].Text.ToLowerInvariant();
            if (!labels.Any(label => DocumentFacts.ContainsWord(lower, label))) continue;
            var value = find(lines[i].Text);
            if (IsEmpty(value) && i + 1 < lines.Count) value = find(lines[i + 1].Text);
            if (!IsEmpty(value)) yield return value!;
        }
    }

    private static bool IsEmpty<T>(T? value) => value is null || value is decimal d && d == 0 || EqualityComparer<T>.Default.Equals(value, default);

    /// <summary>The amounts in <paramref name="line"/>, with dates taken out first.</summary>
    /// <param name="line">The line.</param>
    /// <param name="needsMarker">Only amounts written with "kr", "NOK" or ",-".</param>
    internal static IReadOnlyList<decimal> Amounts(string line, bool needsMarker)
    {
        var text = DateLike().Replace(line, " ");
        var found = new List<decimal>();
        foreach (Match m in AmountPattern().Matches(text))
        {
            var marked = m.Groups["pre"].Success || m.Groups["post"].Success;
            var hasDecimals = m.Groups["dec"].Success;
            if (needsMarker && !marked) continue;
            var whole = Digits(m.Groups["int"].Value);
            // A bare whole number on a labelled line counts only when short: longer ones are order or customer numbers.
            if (!marked && !hasDecimals && whole.Length > 6) continue;
            if (whole.Length is 0 or > 9) continue;
            var value = decimal.Parse(whole, CultureInfo.InvariantCulture);
            if (hasDecimals) value += decimal.Parse(m.Groups["dec"].Value, CultureInfo.InvariantCulture) / 100;
            found.Add(value);
        }
        return found;
    }

    /// <summary>The digits of <paramref name="text"/>, keeping a "-" that stands for a check digit 10.</summary>
    internal static string Digits(string text) => new string(text.Where(c => char.IsAsciiDigit(c) || c == '-').ToArray()).TrimStart('-');

    /// <summary>
    /// An amount: "kr 12 500,00", "12.500,00", "1,234.56", "450,-" or "NOK 99". Thousands may be grouped by
    /// space, dot or comma; the decimals are two digits after a comma or dot.
    /// </summary>
    [GeneratedRegex(@"(?<pre>(?:kr|nok)\.?\s*)?(?<![\d.,])(?<int>\d{1,3}(?:[  .,]\d{3})+|\d+)(?:[,.](?<dec>\d{2}))?(?![\d])(?<post>\s*(?:,-|kr\b|nok\b))?", RegexOptions.IgnoreCase)]
    private static partial Regex AmountPattern();

    /// <summary>Dates and times that would otherwise look like amounts.</summary>
    [GeneratedRegex(@"\d{1,4}[./-]\d{1,2}[./-]\d{2,4}|\d{1,2}:\d{2}")]
    private static partial Regex DateLike();

    /// <summary>A run of digits, possibly grouped by spaces, possibly ending in "-" (a KID's MOD11 check digit 10).</summary>
    [GeneratedRegex(@"(?<!\d)\d(?:[  ]?\d){1,24}-?(?!\d)")]
    private static partial Regex DigitRun();

    /// <summary>A Norwegian account: 4 + 2 + 5 digits, grouped by dots or spaces or not at all.</summary>
    [GeneratedRegex(@"(?<!\d)\d{4}[ .]?\d{2}[ .]?\d{5}(?!\d)")]
    private static partial Regex AccountNumber();

    /// <summary>An organisation number: 9 digits, grouped by three or not.</summary>
    [GeneratedRegex(@"(?<!\d)\d{3}[ .]?\d{3}[ .]?\d{3}(?!\d)")]
    private static partial Regex OrganisationDigits();

    /// <summary>An invoice or order reference: letters, digits, "-" and "/".</summary>
    [GeneratedRegex(@"[A-Za-z0-9][A-Za-z0-9\-/]{1,19}")]
    private static partial Regex Reference();
}
