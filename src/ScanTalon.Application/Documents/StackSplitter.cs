using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents;

/// <summary>
/// Splits a scanned stack into documents at separator pages: blank pages, or separator sheets printed
/// from the app. The separators themselves are left out.
/// </summary>
/// <remarks>
/// Separators next to each other (a separator sheet scanned two-sided has a blank back; two blank pages
/// in a row) count as one, so they never produce an empty file. The pages are only looked at here, when
/// saving, so the stack can be scanned in one go and the split changed afterwards.
/// </remarks>
internal sealed class StackSplitter(IPageImageProcessor images, ISeparatorSheets separators, IPublisher publisher)
{
    /// <summary>The pages grouped into documents, in order; never an empty group.</summary>
    /// <param name="pages">The pages of the stack, in order.</param>
    /// <param name="mode">Where to split.</param>
    /// <param name="cancellationToken">Cancels looking at the pages.</param>
    /// <returns>One group per document; a single group holding every page when <paramref name="mode"/> is <see cref="SplitMode.None"/>.</returns>
    public async Task<IReadOnlyList<IReadOnlyList<ScannedPage>>> SplitAsync(
        IReadOnlyList<ScannedPage> pages, SplitMode mode, CancellationToken cancellationToken)
    {
        if (mode == SplitMode.None || pages.Count < 2) return [pages];

        var groups = new List<IReadOnlyList<ScannedPage>>();
        var current = new List<ScannedPage>();
        var afterSheet = false;
        for (var i = 0; i < pages.Count; i++)
        {
            await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count, ExportStage.FindingSeparators), cancellationToken);
            var page = pages[i];
            bool separator;
            if (mode == SplitMode.BlankPages) separator = await IsBlankAsync(page, cancellationToken);
            else
            {
                // The blank back of a separator sheet goes with it.
                separator = await separators.IsSeparatorAsync(page.ImagePath, cancellationToken)
                            || (afterSheet && await IsBlankAsync(page, cancellationToken));
                afterSheet = separator;
            }

            if (!separator) current.Add(page);
            else if (current.Count > 0)
            {
                groups.Add(current);
                current = [];
            }
        }
        if (current.Count > 0) groups.Add(current);
        // A stack of nothing but separators is still saved, rather than silently producing no file.
        return groups.Count > 0 ? groups : [pages];
    }

    private async Task<bool> IsBlankAsync(ScannedPage page, CancellationToken cancellationToken) =>
        (await images.AnalyzeAsync(page.ImagePath, cancellationToken)).IsBlank;
}
