using System.Globalization;
using System.Text.Json;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Documents.Actions;

/// <summary>
/// What a step before saving answered: other details, and the file's name and folder. Every field is
/// optional; one left out (or null) keeps what ScanTalon found.
/// </summary>
/// <remarks>
/// The answer is a JSON object with the same names as the question (<c>kind</c>, <c>sender</c>,
/// <c>date</c>, <c>dueDate</c>, <c>amount</c>, <c>account</c>, <c>kid</c>, <c>invoiceNumber</c>,
/// <c>organisationNumber</c>) and <c>name</c> and <c>folder</c>. Amounts and dates must be in the fixed
/// form (a JSON number or "12500.00"; "2026-12-15"), as "12 500,00" or "01.12.2026" can be read more than one
/// way; accounts and KIDs must pass their check digits. A value that does not is left out, so a mistake in
/// the step cannot put a wrong sum or account on a payment.
/// </remarks>
/// <param name="Values">The details answered, in the fixed form; a null value removes the detail.</param>
/// <param name="Kind">The kind ("Faktura"), or null to keep.</param>
/// <param name="Sender">The sender, or null to keep.</param>
/// <param name="Name">The file name without folder and extension, made safe for Windows, or null to keep.</param>
/// <param name="Folder">The folder: a full path or one under the save folder, or null to keep.</param>
public sealed record SaveHookAnswer(IReadOnlyDictionary<InsightField, string?> Values, string? Kind, string? Sender, string? Name, string? Folder)
{
    private static readonly (string Key, InsightField Field)[] Fields =
    [
        ("date", InsightField.Date), ("dueDate", InsightField.DueDate), ("amount", InsightField.Amount), ("account", InsightField.Account),
        ("kid", InsightField.Kid), ("invoiceNumber", InsightField.InvoiceNumber), ("organisationNumber", InsightField.OrganisationNumber)
    ];

    /// <summary>Nothing answered: everything stays.</summary>
    public static SaveHookAnswer Nothing { get; } = new(new Dictionary<InsightField, string?>(), null, null, null, null);

    /// <summary>True when the answer changes nothing.</summary>
    public bool IsEmpty => Values.Count == 0 && Kind is null && Sender is null && Name is null && Folder is null;

    /// <summary>
    /// Reads an answer. A program may write other lines too; the JSON object is taken from the first "{" to
    /// the last "}". An empty answer changes nothing.
    /// </summary>
    /// <exception cref="JsonException">The answer holds text but no JSON object.</exception>
    public static SaveHookAnswer Parse(string answer)
    {
        var start = answer.IndexOf('{');
        var end = answer.LastIndexOf('}');
        if (start < 0 || end < start)
            return string.IsNullOrWhiteSpace(answer) ? Nothing : throw new JsonException("The answer is not a JSON object.");

        using var json = JsonDocument.Parse(answer[start..(end + 1)]);
        var root = json.RootElement;
        string? Text(string key) => Property(root, key) is { } p ? p.ValueKind switch
        {
            JsonValueKind.String => p.GetString()?.Trim(),
            JsonValueKind.Number => p.GetRawText(),
            _ => null
        } : null;

        var values = new Dictionary<InsightField, string?>();
        foreach (var (key, field) in Fields)
        {
            if (Property(root, key) is not { } p) continue;
            if (p.ValueKind == JsonValueKind.Null || Text(key) is "") values[field] = null;
            else if (Text(key) is { } text && TryFixed(field, text, out var value)) values[field] = value;
        }
        var name = Text("name") is { Length: > 0 } n ? FileNameTemplate.Clean(n) : null;
        return new SaveHookAnswer(values, Text("kind"), Text("sender"), string.IsNullOrWhiteSpace(name) ? null : name, Text("folder") is { Length: > 0 } f ? f : null);
    }

    /// <summary>The part with this answer applied.</summary>
    public SavePart ApplyTo(SavePart part)
    {
        var insights = part.Insights ?? DocumentInsights.None;
        if (Kind is not null) insights = insights with { Kind = Kind.Length == 0 ? null : Kind };
        if (Sender is not null) insights = insights with { Sender = Sender.Length == 0 ? null : Sender };
        insights = Values.Aggregate(insights, (i, v) => InsightValues.With(i, v.Key, v.Value));
        return part with { Insights = insights, Name = Name ?? part.Name, Folder = Folder ?? part.Folder };
    }

    /// <summary>"name: X; folder: Y; sender: Z", for the test button: the names are the JSON keys, as the step writes them.</summary>
    public string Describe()
    {
        var parts = new List<string>();
        if (Name is not null) parts.Add($"name: {Name}");
        if (Folder is not null) parts.Add($"folder: {Folder}");
        if (Kind is not null) parts.Add($"kind: {Kind}");
        if (Sender is not null) parts.Add($"sender: {Sender}");
        parts.AddRange(Fields.Where(f => Values.ContainsKey(f.Field)).Select(f => $"{f.Key}: {Values[f.Field] ?? "-"}"));
        return parts.Count == 0 ? "{}" : string.Join("; ", parts);
    }

    /// <summary>A value in the fixed form: amounts with a decimal point and no thousands separators, dates as yyyy-MM-dd; others as the user would type them.</summary>
    private static bool TryFixed(InsightField field, string text, out string? value)
    {
        value = null;
        switch (field)
        {
            case InsightField.Amount:
                if (!decimal.TryParse(text.Replace(" ", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || amount <= 0) return false;
                value = Math.Round(amount, 2).ToString("0.00", CultureInfo.InvariantCulture);
                return true;
            case InsightField.Date or InsightField.DueDate:
                if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
                value = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return true;
            default:
                return InsightValues.TryParse(field, text, CultureInfo.InvariantCulture, out value);
        }
    }

    private static JsonElement? Property(JsonElement root, string key) =>
        root.ValueKind == JsonValueKind.Object
            ? root.EnumerateObject().Where(p => p.Name.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(p => (JsonElement?)p.Value).FirstOrDefault()
            : null;
}
