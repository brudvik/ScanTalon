using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Naming;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Insights;

/// <summary>What the document is and the numbers on it, read from its text.</summary>
/// <param name="Kind">The kind of document ("Faktura", "Receipt"), or null.</param>
/// <param name="Sender">Who sent it (the largest text at the top of the first page), or null.</param>
/// <param name="Date">The document's date, or null.</param>
/// <param name="DueDate">When it must be paid, or null.</param>
/// <param name="Amount">The sum to pay, or null.</param>
/// <param name="Kid">The payment reference (KID), or null.</param>
/// <param name="Account">The account to pay to, as "1234.56.78903", or null.</param>
/// <param name="InvoiceNumber">The invoice number, or null.</param>
/// <param name="OrganisationNumber">The sender's organisation number, or null.</param>
public sealed record DocumentInsights(
    string? Kind, string? Sender, DateOnly? Date, DateOnly? DueDate, decimal? Amount,
    string? Kid, string? Account, string? InvoiceNumber, string? OrganisationNumber)
{
    /// <summary>Nothing was found.</summary>
    public static DocumentInsights None { get; } = new(null, null, null, null, null, null, null, null, null);

    /// <summary>True when at least one of the payment numbers was found, so there is something to copy.</summary>
    public bool HasPaymentDetails => Amount is not null || Kid is not null || Account is not null || DueDate is not null;

    /// <summary>
    /// Reads the insights from the text of a document's first pages: kind, sender and date from the first,
    /// the payment numbers from whichever page has them first (the giro is often on the last page).
    /// </summary>
    /// <param name="pages">The recognized text of the pages, in order; null for a page that could not be read.</param>
    /// <param name="today">For telling a real date from a number that looks like one.</param>
    /// <param name="hints">
    /// Labels learned from the user's corrections (see <see cref="FieldHint"/>); those of the document's
    /// sender are tried before the general rules.
    /// </param>
    public static DocumentInsights Read(IReadOnlyList<RecognizedText?> pages, DateOnly today, IEnumerable<FieldHint>? hints = null)
    {
        var read = pages.Where(p => p is not null).Select(p => (Text: p!, Lines: DocumentFacts.Lines(p!))).ToList();
        if (read.Count == 0) return None;
        var first = read[0];
        var sender = DocumentFacts.Sender(first.Lines, first.Text.ImageHeight);

        T? FirstFound<T>(Func<IReadOnlyList<TextLine>, T?> find) =>
            read.Select(p => find(p.Lines)).FirstOrDefault(v => v is not null);

        var insights = new DocumentInsights(
            DocumentFacts.Kind(first.Lines),
            sender,
            DocumentFacts.FindDate(first.Text, today),
            FirstFound(l => FieldReader.DueDate(l)),
            FirstFound(l => FieldReader.Amount(l)),
            FirstFound(l => FieldReader.Kid(l)),
            FirstFound(l => FieldReader.Account(l)),
            FirstFound(l => FieldReader.InvoiceNumber(l)),
            FirstFound(l => FieldReader.OrganisationNumber(l)));

        // What the sender's own labels give replaces the general guess; where they give nothing, the guess stays.
        foreach (var hint in FieldHint.For(hints ?? [], sender))
            if (FirstFound(l => FieldLearner.Read(hint.Field, l, [hint.Label])) is { } learned)
                insights = InsightValues.With(insights, hint.Field, learned);
        return insights;
    }
}

/// <summary>Reads what the document is and the numbers on it (see <see cref="DocumentInsights"/>).</summary>
/// <param name="Language">The OCR language to read pages in.</param>
/// <param name="PageIds">Only these pages; null for the whole document.</param>
/// <param name="Hints">Labels learned per sender from the user's corrections; null for none.</param>
/// <param name="OnlyIfRead">
/// Do not read any page now: use the text read already (by the background reading), and return
/// <see cref="DocumentInsights.None"/> while the first page is not read yet. For refreshing the details
/// shown next to the pages without competing with a scan.
/// </param>
public sealed record DocumentInsightsQuery(
    string Language, IReadOnlyList<Guid>? PageIds = null, bool OnlyIfRead = false, IReadOnlyList<FieldHint>? Hints = null)
    : IRequest<DocumentInsights>;

/// <summary>Handles <see cref="DocumentInsightsQuery"/>.</summary>
internal sealed class DocumentInsightsHandler(IDocumentSession session, PageTextReader textReader, TimeProvider clock)
    : IRequestHandler<DocumentInsightsQuery, DocumentInsights>
{
    /// <summary>How many pages are read: the first page holds most of it, the giro may be on the second or third.</summary>
    internal const int PagesRead = 3;

    /// <summary>Reads the first pages (from the cache when it can) and picks out the insights.</summary>
    /// <param name="request">Language, pages and whether to read now.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The insights; <see cref="DocumentInsights.None"/> when nothing could be read.</returns>
    public async Task<DocumentInsights> Handle(DocumentInsightsQuery request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock)
            pages = session.Document.Pages.Where(p => request.PageIds is null || request.PageIds.Contains(p.Id)).Take(PagesRead).ToList();
        if (pages.Count == 0 || request.OnlyIfRead && !textReader.IsRead(pages[0], request.Language)) return DocumentInsights.None;

        var texts = new List<RecognizedText?>(pages.Count);
        foreach (var page in pages)
        {
            if (request.OnlyIfRead && !textReader.IsRead(page, request.Language)) break;
            texts.Add(await textReader.ReadAsync(page, request.Language, cancellationToken));
        }
        return DocumentInsights.Read(texts, DateOnly.FromDateTime(clock.GetLocalNow().DateTime), request.Hints);
    }
}
