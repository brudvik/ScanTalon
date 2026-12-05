using System.Globalization;
using System.IO;
using System.Text.Json;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Documents.Actions;

/// <summary>Where a scan that ended in a save was started, for receivers that treat them differently.</summary>
public enum SaveSource
{
    /// <summary>In the window: Save, Save as, Scan to folder.</summary>
    App,

    /// <summary>Ctrl+Alt+S from any program.</summary>
    Shortcut,

    /// <summary>The scanner's own panel.</summary>
    Panel
}

/// <summary>One saved document, as the actions after saving get it.</summary>
/// <param name="Files">The files written: one, or one per page for JPEG and PNG.</param>
/// <param name="Insights">What was read from the document; <see cref="DocumentInsights.None"/> when its text was not read.</param>
/// <param name="Profile">The scan profile's name, or null for custom settings.</param>
/// <param name="Pages">How many pages the document has.</param>
/// <param name="Source">Where the scan or save was started.</param>
public sealed record SavedDocument(IReadOnlyList<string> Files, DocumentInsights Insights, string? Profile, int Pages, SaveSource Source)
{
    /// <summary>
    /// The placeholder values: <c>file</c>, <c>files</c>, <c>folder</c>, <c>name</c>, <c>kind</c>,
    /// <c>sender</c>, <c>date</c>, <c>duedate</c>, <c>amount</c>, <c>account</c>, <c>kid</c>,
    /// <c>invoice</c>, <c>org</c>, <c>profile</c>, <c>pages</c>, <c>source</c>, <c>json</c>. Missing
    /// details are empty. Dates are "2026-12-15" and sums "12500.00", whatever the user's language.
    /// </summary>
    public IReadOnlyDictionary<string, string> Values()
    {
        var first = Files.Count > 0 ? Files[0] : "";
        var i = Insights;
        return new Dictionary<string, string>
        {
            ["file"] = first,
            ["files"] = string.Join(' ', Files.Select(f => $"\"{f}\"")),
            ["folder"] = Path.GetDirectoryName(first) ?? "",
            ["name"] = Path.GetFileNameWithoutExtension(first),
            ["kind"] = i.Kind ?? "",
            ["sender"] = i.Sender ?? "",
            ["date"] = InsightValues.Get(i, InsightField.Date) ?? "",
            ["duedate"] = InsightValues.Get(i, InsightField.DueDate) ?? "",
            ["amount"] = InsightValues.Get(i, InsightField.Amount) ?? "",
            ["account"] = i.Account?.Replace(".", "") ?? "",
            ["kid"] = i.Kid ?? "",
            ["invoice"] = i.InvoiceNumber ?? "",
            ["org"] = i.OrganisationNumber?.Replace(" ", "") ?? "",
            ["profile"] = Profile ?? "",
            ["pages"] = Pages.ToString(CultureInfo.InvariantCulture),
            ["source"] = Source.ToString().ToLowerInvariant(),
            ["json"] = Json()
        };
    }

    /// <summary>Everything as one JSON object: what programs read from standard input and what webhooks receive.</summary>
    public string Json()
    {
        var i = Insights;
        string? Get(InsightField field) => InsightValues.Get(i, field);
        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["files"] = Files,
            ["kind"] = i.Kind,
            ["sender"] = i.Sender,
            ["date"] = Get(InsightField.Date),
            ["dueDate"] = Get(InsightField.DueDate),
            ["amount"] = Get(InsightField.Amount),
            ["account"] = i.Account?.Replace(".", ""),
            ["kid"] = i.Kid,
            ["invoiceNumber"] = i.InvoiceNumber,
            ["organisationNumber"] = i.OrganisationNumber?.Replace(" ", ""),
            ["profile"] = Profile,
            ["pages"] = Pages,
            ["source"] = Source.ToString().ToLowerInvariant()
        }, JsonOptions);
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
