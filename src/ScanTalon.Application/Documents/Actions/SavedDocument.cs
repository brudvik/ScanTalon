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
    Panel,

    /// <summary>The command line (<c>ScanTalon.exe --scan</c>), from a script, a shortcut or a Stream Deck button.</summary>
    CommandLine,

    /// <summary>The local API (<c>POST /scan</c>), from another program on this computer.</summary>
    Api,

    /// <summary>A file that arrived in the watched folder, typically from the scanner's "Scan to network folder".</summary>
    Folder
}

/// <summary>One saved document, as the actions after saving get it.</summary>
/// <param name="Files">The files written: one, or one per page for JPEG and PNG.</param>
/// <param name="Insights">What was read from the document; <see cref="DocumentInsights.None"/> when its text was not read.</param>
/// <param name="Profile">The scan profile's name, or null for custom settings.</param>
/// <param name="Pages">How many pages the document has.</param>
/// <param name="Source">Where the scan or save was started.</param>
/// <param name="Text">
/// The recognised text of the pages that were read (for the name, the details or a searchable PDF), for
/// receivers that search or classify; empty when none was read. Only in the JSON: it is too long for an
/// argument or an environment variable.
/// </param>
/// <param name="Id">
/// The SHA-256 of the file(s) (see <see cref="IdOf"/>): the same document always has the same id, so a
/// receiver that gets it twice (after "Try again", or from the queue) can tell.
/// </param>
public sealed record SavedDocument(
    IReadOnlyList<string> Files, DocumentInsights Insights, string? Profile, int Pages, SaveSource Source, string Text = "", string Id = "")
{
    /// <summary>The id of the document made of <paramref name="files"/>: the SHA-256 of their contents, in order, as lower-case hex; empty when one cannot be read.</summary>
    public static string IdOf(IEnumerable<string> files)
    {
        try
        {
            using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            foreach (var file in files)
            {
                using var stream = File.OpenRead(file);
                int read;
                while ((read = stream.Read(buffer)) > 0) hash.AppendData(buffer, 0, read);
            }
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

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
            ["id"] = Id,
            // Without the text: arguments and environment variables have a length limit the text could pass.
            ["json"] = (this with { Text = "" }).Json()
        };
    }

    /// <summary>Everything as one JSON object: what programs read from standard input and what webhooks receive.</summary>
    public string Json() => JsonSerializer.Serialize(Fields(), JsonOptions);

    /// <summary>Everything as one JSON object with <paramref name="extra"/> added at the end (the suggested name, for a step before saving).</summary>
    public string Json(IReadOnlyDictionary<string, object?> extra)
    {
        var fields = Fields();
        foreach (var (key, value) in extra) fields[key] = value;
        return JsonSerializer.Serialize(fields, JsonOptions);
    }

    /// <summary>The fields of <see cref="Json()"/>, in their order.</summary>
    private Dictionary<string, object?> Fields()
    {
        var i = Insights;
        string? Get(InsightField field) => InsightValues.Get(i, field);
        return new Dictionary<string, object?>
        {
            ["id"] = Id.Length == 0 ? null : Id,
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
            ["source"] = Source.ToString().ToLowerInvariant(),
            ["text"] = Text.Length == 0 ? null : Text
        };
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
