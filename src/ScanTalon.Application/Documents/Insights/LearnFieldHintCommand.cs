using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Naming;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Insights;

/// <summary>
/// The user corrected a number in the document details: find the label the sender writes next to it, so
/// the next document from that sender is read right (see <see cref="FieldHint"/>).
/// </summary>
/// <param name="Language">The OCR language the pages were read in.</param>
/// <param name="Field">The number corrected.</param>
/// <param name="Value">The corrected value, in the fixed form of <see cref="InsightValues"/>.</param>
/// <returns>The hint to keep; null when the sender is unknown, or the value is not on the pages as text.</returns>
public sealed record LearnFieldHintCommand(string Language, InsightField Field, string Value) : IRequest<FieldHint?>;

/// <summary>Handles <see cref="LearnFieldHintCommand"/>.</summary>
internal sealed class LearnFieldHintHandler(IDocumentSession session, PageTextReader textReader)
    : IRequestHandler<LearnFieldHintCommand, FieldHint?>
{
    /// <summary>Looks for the value on the first pages, as <see cref="DocumentInsightsQuery"/> reads them, using the cached text.</summary>
    /// <param name="request">Language, field and value.</param>
    /// <param name="cancellationToken">Cancels reading a page that was not read yet.</param>
    /// <returns>The hint, or null.</returns>
    public async Task<FieldHint?> Handle(LearnFieldHintCommand request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock)
            pages = session.Document.Pages.Take(DocumentInsightsHandler.PagesRead).ToList();

        string? sender = null;
        foreach (var page in pages)
        {
            if (await textReader.ReadAsync(page, request.Language, cancellationToken) is not { } text) continue;
            var lines = DocumentFacts.Lines(text);
            sender ??= DocumentFacts.Sender(lines, text.ImageHeight);
            if (sender is null) return null; // nothing to tie the label to
            if (FieldLearner.LabelFor(lines, request.Field, request.Value) is { } label)
                return new FieldHint(sender, request.Field, label);
        }
        return null;
    }
}
