using ScanTalon.Application.Abstractions;

namespace ScanTalon.Application.Documents.Naming;

/// <summary>Guessing who sent a document, from the text on its first page.</summary>
/// <remarks>
/// <para>
/// The sender is the piece of text in the top part of the page with the largest letters: on letters,
/// invoices and receipts that is the company name or the logo text.
/// </para>
/// <para>
/// A row is first cut into pieces where its words stand far apart. Invoices often put the company name
/// on the left and "Faktura" on the right of the same row; read as one line, the document word would rule
/// the whole row out and the company name would be lost.
/// </para>
/// <para>
/// When several pieces are about as large, the top one wins. Company names stand above the table
/// headings and section titles that are set in the same size further down.
/// </para>
/// </remarks>
internal static partial class DocumentFacts
{
    /// <summary>Only the top of the page is searched for the sender: below it is the body of the letter.</summary>
    private const double SenderArea = 0.4;

    /// <summary>
    /// A gap between two words wider than this many times their height splits a row: well above the space
    /// between words of a name, and below the gap between columns.
    /// </summary>
    private const double ColumnGap = 2.0;

    /// <summary>Pieces at least this share of the largest one's height count as the same size.</summary>
    private const double SameSize = 0.9;

    /// <summary>The longest piece taken as a sender; longer ones are sentences, not names.</summary>
    private const int MaxSenderLength = 40;

    /// <summary>The sender: the largest piece of text in the top part of the page, or null.</summary>
    /// <param name="text">The first page's recognized text.</param>
    public static string? Sender(RecognizedText text)
    {
        var candidates = Pieces(text)
            .Where(p => p.Top < text.ImageHeight * SenderArea && Letters(p.Text) >= 3 && p.Text.Length <= MaxSenderLength)
            .Where(p => DocumentType(p.Text) is null && FindDates(p.Text).Count == 0)
            .ToList();
        if (candidates.Count == 0) return null;
        var largest = candidates.Max(p => p.Height);
        return candidates.Where(p => p.Height >= largest * SameSize).MinBy(p => p.Top)!.Text;
    }

    /// <summary>The rows of the page, each cut where its words stand more than <see cref="ColumnGap"/> apart.</summary>
    /// <param name="text">The page's recognized text.</param>
    internal static IEnumerable<TextLine> Pieces(RecognizedText text)
    {
        foreach (var row in Rows(text))
        {
            var height = row.Select(w => w.Height).Order().ElementAt(row.Count / 2);
            var piece = new List<RecognizedWord> { row[0] };
            foreach (var word in row.Skip(1))
            {
                var previous = piece[^1];
                if (word.X - (previous.X + previous.Width) > height * ColumnGap)
                {
                    yield return ToLine(piece);
                    piece = [];
                }
                piece.Add(word);
            }
            yield return ToLine(piece);
        }
    }
}
