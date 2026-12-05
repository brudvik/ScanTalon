using ScanTalon.Application.Abstractions;

namespace ScanTalon.Application.Documents.Insights;

/// <summary>
/// Writes what was read from a document into the PDF's own properties: a subject and tags that Windows
/// and PDF viewers show, and the numbers under names of their own, so the archive can be searched and
/// sorted by sender, sum or due date, and rebuilt from the files alone.
/// </summary>
/// <remarks>
/// The property names are English and fixed (<c>DocumentKind</c>, <c>Sender</c>, <c>Amount</c>, …),
/// and the values are written in a form that does not depend on the language: "12500.00", "2026-12-15".
/// </remarks>
public static class InsightMetadata
{
    /// <summary>
    /// <paramref name="details"/> with the subject, tags and properties from <paramref name="insights"/>.
    /// What the user wrote stays: these fill in, they do not replace.
    /// </summary>
    /// <param name="details">The details from the Save card.</param>
    /// <param name="insights">What was read; <see cref="DocumentInsights.None"/> adds nothing.</param>
    /// <param name="subject">The subject in the user's language ("Faktura from Example AS"), or null for none.</param>
    public static PdfDetails Apply(PdfDetails details, DocumentInsights insights, string? subject)
    {
        var properties = new Dictionary<string, string>(details.Properties ?? new Dictionary<string, string>());
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) properties.TryAdd(name, value.Trim());
        }

        Add("DocumentKind", insights.Kind);
        Add("Sender", insights.Sender);
        foreach (var (name, field) in Fields)
            Add(name, InsightValues.Get(insights, field));

        var keywords = string.Join("; ", new[] { insights.Kind, insights.Sender }.Where(k => !string.IsNullOrWhiteSpace(k)));
        return details with
        {
            Subject = string.IsNullOrWhiteSpace(details.Subject) ? subject : details.Subject,
            Keywords = string.IsNullOrWhiteSpace(details.Keywords) && keywords.Length > 0 ? keywords : details.Keywords,
            Properties = properties.Count > 0 ? properties : null
        };
    }

    /// <summary>The numbers and the property names they are written under.</summary>
    private static readonly (string Name, Domain.Documents.InsightField Field)[] Fields =
    [
        ("DocumentDate", Domain.Documents.InsightField.Date),
        ("DueDate", Domain.Documents.InsightField.DueDate),
        ("Amount", Domain.Documents.InsightField.Amount),
        ("Account", Domain.Documents.InsightField.Account),
        ("Kid", Domain.Documents.InsightField.Kid),
        ("InvoiceNumber", Domain.Documents.InsightField.InvoiceNumber),
        ("OrganisationNumber", Domain.Documents.InsightField.OrganisationNumber)
    ];
}
