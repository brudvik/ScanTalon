using System.Text.Json;

namespace ScanTalon.Application.Documents.Naming;

/// <summary>
/// The words that recognize what a document is and when it was written: document types ("invoice"),
/// month names and date labels, and the labels next to the numbers of an invoice ("amount due", "KID"),
/// in Norwegian and English.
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

    /// <summary>Labels of the sum to pay ("til betaling", "amount due"); they win over the plain <see cref="AmountLabels"/>.</summary>
    public IReadOnlyList<string> AmountDueLabels { get; init; } = [];

    /// <summary>Labels of a sum that may be the one to pay ("sum", "total").</summary>
    public IReadOnlyList<string> AmountLabels { get; init; } = [];

    /// <summary>Labels of the due date ("forfallsdato", "due date").</summary>
    public IReadOnlyList<string> DueLabels { get; init; } = [];

    /// <summary>Labels of the payment reference ("KID").</summary>
    public IReadOnlyList<string> KidLabels { get; init; } = [];

    /// <summary>Labels of the account to pay to ("kontonummer", "account").</summary>
    public IReadOnlyList<string> AccountLabels { get; init; } = [];

    /// <summary>Labels of the invoice number ("fakturanr", "invoice no").</summary>
    public IReadOnlyList<string> InvoiceNumberLabels { get; init; } = [];

    /// <summary>Labels of the sender's organisation number ("org.nr", "MVA").</summary>
    public IReadOnlyList<string> OrganisationLabels { get; init; } = [];

    /// <summary>The shape of the JSON file.</summary>
    private sealed record File(
        Dictionary<string, string> DocumentTypes, Dictionary<string, int> Months, List<string> DateLabels,
        List<string>? AmountDueLabels, List<string>? AmountLabels, List<string>? DueLabels, List<string>? KidLabels,
        List<string>? AccountLabels, List<string>? InvoiceNumberLabels, List<string>? OrganisationLabels);

    private static DocumentWords Load()
    {
        using var stream = typeof(DocumentWords).Assembly.GetManifestResourceStream("ScanTalon.DocumentWords.json")
                           ?? throw new InvalidOperationException("document-words.json is not embedded.");
        var file = JsonSerializer.Deserialize<File>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? throw new InvalidOperationException("document-words.json is empty.");
        return new DocumentWords
        {
            DocumentTypes = file.DocumentTypes, Months = file.Months, DateLabels = file.DateLabels,
            AmountDueLabels = file.AmountDueLabels ?? [], AmountLabels = file.AmountLabels ?? [], DueLabels = file.DueLabels ?? [],
            KidLabels = file.KidLabels ?? [], AccountLabels = file.AccountLabels ?? [],
            InvoiceNumberLabels = file.InvoiceNumberLabels ?? [], OrganisationLabels = file.OrganisationLabels ?? []
        };
    }
}
