using System.Text.Json;

namespace ScanTalon.Application.Documents.Naming;

/// <summary>
/// The words that recognize what a document is and when it was written: document types ("invoice"),
/// month names and date labels, in Norwegian and English.
/// </summary>
/// <remarks>
/// They live in <c>document-words.json</c> (embedded in the assembly) rather than in code: they are data
/// for reading documents, not text the app shows, and documents come in either language whatever the
/// language of the app. Add a word there to recognize it.
/// </remarks>
internal sealed class DocumentWords
{
    /// <summary>The words, read once from the embedded file.</summary>
    public static DocumentWords Instance { get; } = Load();

    /// <summary>Lower-case word or phrase → the name used in a file name, e.g. "faktura" → "Faktura".</summary>
    public required IReadOnlyDictionary<string, string> DocumentTypes { get; init; }

    /// <summary>Lower-case month name or abbreviation → month number.</summary>
    public required IReadOnlyDictionary<string, int> Months { get; init; }

    /// <summary>Lower-case labels that usually stand next to the document's date ("invoice date").</summary>
    public required IReadOnlyList<string> DateLabels { get; init; }

    /// <summary>The shape of the JSON file.</summary>
    private sealed record File(Dictionary<string, string> DocumentTypes, Dictionary<string, int> Months, List<string> DateLabels);

    private static DocumentWords Load()
    {
        using var stream = typeof(DocumentWords).Assembly.GetManifestResourceStream("ScanTalon.DocumentWords.json")
                           ?? throw new InvalidOperationException("document-words.json is not embedded.");
        var file = JsonSerializer.Deserialize<File>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? throw new InvalidOperationException("document-words.json is empty.");
        return new DocumentWords { DocumentTypes = file.DocumentTypes, Months = file.Months, DateLabels = file.DateLabels };
    }
}
