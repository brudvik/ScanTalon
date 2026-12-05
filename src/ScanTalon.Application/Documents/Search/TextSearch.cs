using System.Globalization;
using ScanTalon.Application.Abstractions;

namespace ScanTalon.Application.Documents.Search;

/// <summary>Where a search hit lies on a page, in fractions (0–1) of the page as shown (after its rotation).</summary>
/// <param name="Left">Left edge.</param>
/// <param name="Top">Top edge.</param>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
public sealed record TextBox(double Left, double Top, double Width, double Height);

/// <summary>Finds words and phrases in recognized text.</summary>
/// <remarks>
/// <para>
/// Matching ignores case and the punctuation around words ("Faktura:" matches "faktura"), but keeps
/// the extra Norwegian letters apart from a, o and e, as they are different letters, not accented ones.
/// </para>
/// <para>
/// One word matches anywhere inside a word ("bank" finds "Sparebanken"), so a search finds compounds,
/// which are common in Norwegian. Several words must follow each other: the first may end a word, the
/// last may begin one, and those between must be whole words.
/// </para>
/// </remarks>
public static class TextSearch
{
    /// <summary>Every place <paramref name="query"/> occurs in <paramref name="text"/>, in reading order.</summary>
    /// <param name="text">The recognized text of a page.</param>
    /// <param name="query">What to look for: a word, part of a word or a phrase.</param>
    /// <returns>One entry per hit: the boxes of its words, in fractions of the page.</returns>
    public static IReadOnlyList<IReadOnlyList<TextBox>> Find(RecognizedText text, string query)
    {
        var tokens = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Normalize).Where(t => t.Length > 0).ToList();
        if (tokens.Count == 0 || text.ImageWidth <= 0 || text.ImageHeight <= 0) return [];

        // Words that are only punctuation (a dash, a bullet) are neither matched nor stepped over.
        var words = text.Words.Select(w => (Word: w, Key: Normalize(w.Text))).Where(w => w.Key.Length > 0).ToList();
        var hits = new List<IReadOnlyList<TextBox>>();
        for (var i = 0; i + tokens.Count <= words.Count; i++)
        {
            if (Matches(words, i, tokens))
                hits.Add(words.Skip(i).Take(tokens.Count).Select(w => Box(w.Word, text)).ToList());
        }
        return hits;
    }

    /// <summary>Lower case, without the punctuation around the word.</summary>
    /// <param name="word">A recognized word or a word of the query.</param>
    /// <remarks>Anything that is not a letter or digit counts as punctuation: quotes, brackets, dashes and bullets of every kind.</remarks>
    internal static string Normalize(string word)
    {
        int start = 0, end = word.Length;
        while (start < end && !char.IsLetterOrDigit(word[start])) start++;
        while (end > start && !char.IsLetterOrDigit(word[end - 1])) end--;
        return word[start..end].ToLower(CultureInfo.InvariantCulture);
    }

    private static bool Matches(List<(RecognizedWord Word, string Key)> words, int start, List<string> tokens)
    {
        if (tokens.Count == 1) return words[start].Key.Contains(tokens[0], StringComparison.Ordinal);
        for (var k = 0; k < tokens.Count; k++)
        {
            var key = words[start + k].Key;
            var ok = k == 0 ? key.EndsWith(tokens[k], StringComparison.Ordinal)
                : k == tokens.Count - 1 ? key.StartsWith(tokens[k], StringComparison.Ordinal)
                : key == tokens[k];
            if (!ok) return false;
        }
        return true;
    }

    private static TextBox Box(RecognizedWord word, RecognizedText text) => new(
        word.X / text.ImageWidth, word.Y / text.ImageHeight, word.Width / text.ImageWidth, word.Height / text.ImageHeight);
}
