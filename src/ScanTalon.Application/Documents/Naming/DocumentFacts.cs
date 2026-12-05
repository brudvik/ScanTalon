using System.Globalization;
using System.Text.RegularExpressions;
using ScanTalon.Application.Abstractions;

namespace ScanTalon.Application.Documents.Naming;

/// <summary>A line of recognized text.</summary>
/// <param name="Text">The words of the line, left to right.</param>
/// <param name="Top">Top edge of the line, in pixels of the page as shown.</param>
/// <param name="Height">The typical height of its words: big for headings and logos, small for body text.</param>
internal sealed record TextLine(string Text, double Top, double Height);

/// <summary>
/// Guesses a title ("Faktura Acme AS") and the document's date from the text on its first page, to
/// suggest a file name.
/// </summary>
/// <remarks>
/// <para>
/// The title: when a word for the kind of document appears ("Faktura", "Invoice", see
/// <see cref="DocumentWords"/>), it leads the title. The sender is guessed as the line in the top part of
/// the page with the largest letters, which on letters, invoices and receipts is the company name or the
/// logo text.
/// </para>
/// <para>
/// The date: dates are looked for as 05.12.2026, 5/12/26, 2026-12-05 and "5. desember 2026" or
/// "December 5, 2026". A date on a line with a date label ("Fakturadato") wins over others; otherwise
/// the first in reading order. Dates far in the past or the future are ignored (customer numbers and
/// the like can look like dates).
/// </para>
/// </remarks>
internal static partial class DocumentFacts
{
    /// <summary>Only the top of the page is searched for the sender: below it is the body of the letter.</summary>
    private const double SenderArea = 0.4;

    /// <summary>The longest title used; longer ones are cut at a word boundary.</summary>
    private const int MaxTitleLength = 60;

    /// <summary>Groups words into lines by how their boxes overlap vertically, top to bottom.</summary>
    public static IReadOnlyList<TextLine> Lines(RecognizedText text)
    {
        var lines = new List<(double Top, double Bottom, List<RecognizedWord> Words)>();
        foreach (var word in text.Words.Where(w => !string.IsNullOrWhiteSpace(w.Text)).OrderBy(w => w.Y))
        {
            var middle = word.Y + word.Height / 2;
            var line = lines.FindIndex(l => middle >= l.Top && middle <= l.Bottom);
            if (line < 0) lines.Add((word.Y, word.Y + word.Height, [word]));
            else lines[line].Words.Add(word);
        }
        return lines
            .Select(l => new TextLine(
                string.Join(" ", l.Words.OrderBy(w => w.X).Select(w => w.Text)),
                l.Top,
                l.Words.Select(w => w.Height).Order().ElementAt(l.Words.Count / 2)))
            .ToList();
    }

    /// <summary>"Faktura Acme AS", "Acme AS" or "Faktura"; null when the page gives nothing usable.</summary>
    public static string? GuessTitle(RecognizedText text)
    {
        var lines = Lines(text);
        if (lines.Count == 0) return null;

        var kind = Kind(lines);
        var sender = Sender(lines, text.ImageHeight);

        var title = string.Join(" ", new[] { kind, sender }.Where(t => !string.IsNullOrWhiteSpace(t)));
        if (title.Length == 0) return null;
        if (title.Length > MaxTitleLength)
        {
            var cut = title.LastIndexOf(' ', MaxTitleLength);
            title = title[..(cut > 0 ? cut : MaxTitleLength)];
        }
        return title;
    }

    /// <summary>The kind of document ("Faktura", "Invoice"): the first document type named, or null.</summary>
    public static string? Kind(IReadOnlyList<TextLine> lines) =>
        lines.Select(l => DocumentType(l.Text)).FirstOrDefault(k => k is not null);

    /// <summary>The sender: the line in the top part of the page with the largest letters, or null.</summary>
    /// <param name="lines">The page's lines.</param>
    /// <param name="imageHeight">The height of the page in the same pixels as the lines.</param>
    public static string? Sender(IReadOnlyList<TextLine> lines, int imageHeight) => lines
        .Where(l => l.Top < imageHeight * SenderArea && Letters(l.Text) >= 3 && l.Text.Length <= 40)
        .Where(l => DocumentType(l.Text) is null && FindDates(l.Text).Count == 0)
        .MaxBy(l => l.Height)?.Text;

    /// <summary>The document's date, or null when none is found within a plausible range of <paramref name="today"/>.</summary>
    public static DateOnly? FindDate(RecognizedText text, DateOnly today)
    {
        var earliest = new DateOnly(1990, 1, 1);
        var latest = today.AddYears(1);
        DateOnly? first = null;
        foreach (var line in Lines(text))
        {
            var dates = FindDates(line.Text).Where(d => d >= earliest && d <= latest).ToList();
            if (dates.Count == 0) continue;
            var lower = line.Text.ToLowerInvariant();
            if (DocumentWords.Instance.DateLabels.Any(label => ContainsWord(lower, label))) return dates[0];
            first ??= dates[0];
        }
        return first;
    }

    /// <summary>Every date written in <paramref name="line"/>, in order.</summary>
    internal static IReadOnlyList<DateOnly> FindDates(string line)
    {
        var found = new List<(int At, DateOnly Date)>();
        var lower = line.ToLowerInvariant();
        foreach (Match m in NumericDate().Matches(lower))
            Add(m.Index, Year(m.Groups["y"].Value), Number(m.Groups["m"].Value), Number(m.Groups["d"].Value));
        foreach (Match m in IsoDate().Matches(lower))
            Add(m.Index, Number(m.Groups["y"].Value), Number(m.Groups["m"].Value), Number(m.Groups["d"].Value));
        foreach (Match m in DayMonthYear().Matches(lower))
            if (DocumentWords.Instance.Months.TryGetValue(m.Groups["m"].Value, out var month))
                Add(m.Index, Number(m.Groups["y"].Value), month, Number(m.Groups["d"].Value));
        foreach (Match m in MonthDayYear().Matches(lower))
            if (DocumentWords.Instance.Months.TryGetValue(m.Groups["m"].Value, out var month))
                Add(m.Index, Number(m.Groups["y"].Value), month, Number(m.Groups["d"].Value));
        return found.OrderBy(f => f.At).Select(f => f.Date).ToList();

        void Add(int at, int year, int month, int day)
        {
            if (month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(Math.Clamp(year, 1, 9999), month) && year is >= 1 and <= 9999)
                found.Add((at, new DateOnly(year, month, day)));
        }
    }

    /// <summary>
    /// The document type named first in the line ("reminder of invoice" is a reminder), or null. The
    /// longer word wins at the same place ("credit note" over a shorter word inside it).
    /// </summary>
    private static string? DocumentType(string line)
    {
        var lower = line.ToLowerInvariant();
        return DocumentWords.Instance.DocumentTypes
            .Select(kv => (At: WordAt(lower, kv.Key), kv.Key, kv.Value))
            .Where(m => m.At >= 0)
            .OrderBy(m => m.At).ThenByDescending(m => m.Key.Length)
            .Select(m => m.Value)
            .FirstOrDefault();
    }

    /// <summary>True when <paramref name="phrase"/> appears in <paramref name="text"/> as whole words.</summary>
    internal static bool ContainsWord(string text, string phrase) => WordAt(text, phrase) >= 0;

    /// <summary>Where <paramref name="phrase"/> first appears in <paramref name="text"/> as whole words, or -1.</summary>
    private static int WordAt(string text, string phrase)
    {
        for (var at = text.IndexOf(phrase, StringComparison.Ordinal); at >= 0; at = text.IndexOf(phrase, at + 1, StringComparison.Ordinal))
        {
            var before = at == 0 || !char.IsLetter(text[at - 1]);
            var end = at + phrase.Length;
            var after = end == text.Length || !char.IsLetter(text[end]);
            if (before && after) return at;
        }
        return -1;
    }

    private static int Letters(string text) => text.Count(char.IsLetter);

    private static int Number(string digits) => int.Parse(digits, CultureInfo.InvariantCulture);

    /// <summary>A two-digit year is taken as 20xx: scans of documents from the last century name the full year.</summary>
    private static int Year(string digits) => digits.Length == 2 ? 2000 + Number(digits) : Number(digits);

    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})[./-](?<m>\d{1,2})[./-](?<y>\d{4}|\d{2})(?!\d)")]
    private static partial Regex NumericDate();

    [GeneratedRegex(@"(?<!\d)(?<y>\d{4})-(?<m>\d{2})-(?<d>\d{2})(?!\d)")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})\.?\s+(?<m>\p{L}{3,9})\.?\s+(?<y>\d{4})(?!\d)")]
    private static partial Regex DayMonthYear();

    [GeneratedRegex(@"(?<m>\p{L}{3,9})\.?\s+(?<d>\d{1,2}),?\s+(?<y>\d{4})(?!\d)")]
    private static partial Regex MonthDayYear();
}
