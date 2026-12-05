using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Application.Documents.Naming;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Queries;

/// <summary>
/// Works out what saving will produce: which pages go into which file, and a suggested name for each,
/// filled in from the document's own text when the pattern asks for it.
/// </summary>
/// <param name="Pattern">The file name pattern, e.g. <c>{docdate} {title}</c> (see <see cref="FileNameTemplate"/>).</param>
/// <param name="FallbackTitle">The title to use when none is found, in the user's language ("Scan").</param>
/// <param name="OcrLanguage">Language to read the text in for <c>{title}</c> and <c>{docdate}</c>; null to not read it.</param>
/// <param name="Profile">The scan profile's name, for <c>{profile}</c>.</param>
/// <param name="Split">Whether to split the stack into several files, and where.</param>
/// <param name="PageIds">Only these pages (the pages selected in the list); null for every page.</param>
/// <param name="ReadInsights">
/// Read each file's first pages also when the pattern does not need it, for the kind and sender the
/// archive rules file it by (see <see cref="SavePart.Insights"/>).
/// </param>
/// <param name="Hints">Labels learned per sender from the user's corrections, for the numbers in <see cref="SavePart.Insights"/>.</param>
public sealed record PlanSaveQuery(
    string Pattern, string FallbackTitle, string? OcrLanguage, string? Profile = null, SplitMode Split = SplitMode.None,
    IReadOnlyList<Guid>? PageIds = null, bool ReadInsights = false, IReadOnlyList<FieldHint>? Hints = null)
    : IRequest<SavePlan>;

/// <summary>One file (or, for JPEG and PNG, one set of files) to write.</summary>
/// <param name="PageIds">The pages, in document order.</param>
/// <param name="Name">The suggested file name, without folder and extension.</param>
/// <param name="Insights">What the file is and who sent it, when its text was read; null otherwise.</param>
/// <param name="Folder">
/// Where a step before saving said the file goes: a full path, or a folder under the save folder; null
/// leaves it to the archive rules and the save folder.
/// </param>
public sealed record SavePart(IReadOnlyList<Guid> PageIds, string Name, DocumentInsights? Insights = null, string? Folder = null);

/// <summary>What saving will produce.</summary>
/// <param name="Parts">The files to write, in order; one unless the stack is split.</param>
public sealed record SavePlan(IReadOnlyList<SavePart> Parts);

/// <summary>Handles <see cref="PlanSaveQuery"/>.</summary>
/// <remarks>
/// Only the first page of each file is read now, as that is where letters and invoices carry their sender,
/// kind and date; for the payment details, the next pages are used too when the background reading has
/// read them already (see <see cref="DocumentInsightsQuery"/>). The text is cached (see <see cref="PageTextReader"/>), so making the PDF searchable
/// afterwards does not read that page again.
/// </remarks>
internal sealed class PlanSaveHandler(IDocumentSession session, PageTextReader textReader, StackSplitter splitter, IPublisher publisher, TimeProvider clock)
    : IRequestHandler<PlanSaveQuery, SavePlan>
{
    /// <summary>Splits the pages into files and names each.</summary>
    /// <param name="request">The pattern, fallback title, OCR language and profile.</param>
    /// <param name="cancellationToken">Cancels reading the text.</param>
    /// <returns>The plan; empty when the document has no pages.</returns>
    public async Task<SavePlan> Handle(PlanSaveQuery request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock)
            pages = session.Document.Pages.Where(p => request.PageIds is null || request.PageIds.Contains(p.Id)).ToList();
        if (pages.Count == 0) return new SavePlan([]);

        var groups = await splitter.SplitAsync(pages, request.Split, cancellationToken);
        var now = clock.GetLocalNow().DateTime;
        var readText = request.OcrLanguage is not null && (request.ReadInsights || FileNameTemplate.NeedsText(request.Pattern));
        var today = DateOnly.FromDateTime(now);

        var parts = new List<SavePart>(groups.Count);
        for (var i = 0; i < groups.Count; i++)
        {
            DocumentInsights? insights = null;
            string? title = null;
            if (readText)
            {
                await publisher.Publish(new ExportProgressNotification(i + 1, groups.Count), cancellationToken);
                if (await textReader.ReadAsync(groups[i][0], request.OcrLanguage!, cancellationToken) is { } first)
                {
                    // The giro may be on a later page: take those the background reading has read already.
                    var more = new List<RecognizedText?> { first };
                    foreach (var page in groups[i].Skip(1).Take(DocumentInsightsHandler.PagesRead - 1).TakeWhile(p => textReader.IsRead(p, request.OcrLanguage!)))
                        more.Add(await textReader.ReadAsync(page, request.OcrLanguage!, cancellationToken));
                    insights = DocumentInsights.Read(more, today, request.Hints);
                    title = DocumentFacts.GuessTitle(first);
                }
            }
            var values = new FileNameValues(now, insights?.Date, title, i + 1, request.Profile);
            parts.Add(new SavePart(groups[i].Select(p => p.Id).ToList(), FileNameTemplate.Build(request.Pattern, values, request.FallbackTitle), insights));
        }
        return new SavePlan(parts);
    }
}
