using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Naming;

namespace ScanTalon.Application.Documents.Text;

/// <summary>A paragraph of recognised text, for an editable document.</summary>
/// <param name="Text">The paragraph's lines joined into running text.</param>
/// <param name="IsHeading">Written in clearly larger letters than the body text, such as a title or a section heading.</param>
public sealed record TextParagraph(string Text, bool IsHeading);

/// <summary>
/// Turns the lines recognised on a page back into paragraphs, so the text can be edited as running text
/// in a word processor instead of as one short line after another.
/// </summary>
/// <remarks>
/// <para>
/// Text recognition gives words with their boxes; <see cref="DocumentFacts.Lines"/> groups them into lines.
/// A new paragraph starts where the space between two lines is clearly larger than the ordinary line spacing,
/// and where the letter size changes between heading and body text.
/// </para>
/// <para>
/// A word split at the end of a line ("docu-" / "ment") is joined again when the next line starts with a
/// small letter; a hyphen before a capital letter or a number is kept, as in "Oslo-" / "Bergen".
/// </para>
/// </remarks>
public static class TextParagraphs
{
    /// <summary>Letters this much larger than the body text make a heading.</summary>
    private const double HeadingSize = 1.35;

    /// <summary>A gap between lines larger than this share of the body text's letter height starts a new paragraph.</summary>
    private const double ParagraphGap = 0.9;

    /// <summary>Headings are short; a long line in large letters is body text in a large font.</summary>
    private const int MaxHeadingLength = 90;

    /// <summary>The paragraphs of one page, top to bottom.</summary>
    /// <param name="text">The text recognised on the page.</param>
    public static IReadOnlyList<TextParagraph> Of(RecognizedText text)
    {
        var lines = DocumentFacts.Lines(text).Where(l => l.Text.Trim().Length > 0).ToList();
        if (lines.Count == 0) return [];
        var body = lines.Select(l => l.Height).Order().ElementAt(lines.Count / 2);

        var paragraphs = new List<TextParagraph>();
        var current = new List<string>();
        var heading = false;
        TextLine? previous = null;
        foreach (var line in lines)
        {
            var isHeading = line.Height >= body * HeadingSize && line.Text.Length <= MaxHeadingLength;
            var gap = previous is null ? 0 : line.Top - (previous.Top + previous.Height);
            if (previous is not null && (isHeading != heading || gap > body * ParagraphGap))
            {
                paragraphs.Add(new TextParagraph(Join(current), heading));
                current.Clear();
            }
            current.Add(line.Text.Trim());
            heading = isHeading;
            previous = line;
        }
        paragraphs.Add(new TextParagraph(Join(current), heading));
        return paragraphs;
    }

    /// <summary>Joins the lines of a paragraph with spaces, joining a word split by a hyphen at the end of a line.</summary>
    internal static string Join(IReadOnlyList<string> lines)
    {
        var text = new System.Text.StringBuilder();
        foreach (var line in lines)
        {
            if (text.Length == 0)
            {
                text.Append(line);
                continue;
            }
            var split = text.Length > 1 && text[^1] == '-' && char.IsLetter(text[^2]) && line.Length > 0 && char.IsLower(line[0]);
            if (split) text.Length--;
            else text.Append(' ');
            text.Append(line);
        }
        return text.ToString();
    }
}
