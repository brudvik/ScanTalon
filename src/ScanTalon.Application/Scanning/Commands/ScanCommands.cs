using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;
using MediatR;

namespace ScanTalon.Application.Scanning.Commands;

/// <summary>
/// Scans pages and appends them to the document. From the feeder this is every sheet loaded, on both
/// sides when <see cref="ScanSettings.Duplex"/> is set (a feeder that scans two-sided in one pass).
/// </summary>
/// <param name="Scanner">The scanner's eSCL root.</param>
/// <param name="Settings">Source, colour mode, resolution, intent, area and one-pass duplex.</param>
/// <param name="Options">Blank-page removal and straightening; null for none.</param>
/// <param name="RotateBacks180">
/// For a one-pass duplex scan: turn every back side (every second page) upside down, for originals
/// printed to flip on the short edge. Ignored without <see cref="ScanSettings.Duplex"/>.
/// </param>
public sealed record ScanPagesCommand(Uri Scanner, ScanSettings Settings, ScanOptions? Options = null, bool RotateBacks180 = false) : IRequest<ScanResult>, IChangesDocument;

/// <summary>First step of duplex: scans the front sides of the stack in the feeder.</summary>
/// <param name="Scanner">The scanner's eSCL root.</param>
/// <param name="Settings">Scan settings; the source must be the feeder.</param>
/// <param name="Options">Post-processing; blank-page removal is postponed until the backs are merged.</param>
/// <remarks>
/// Many feeders scan one side only, so two-sided originals take two passes.
/// After this command the user turns the stack over and sends <see cref="ScanDuplexBacksCommand"/>.
/// </remarks>
public sealed record ScanDuplexFrontsCommand(Uri Scanner, ScanSettings Settings, ScanOptions? Options = null) : IRequest<ScanResult>, IChangesDocument;

/// <summary>Second step of duplex: scans the turned-over stack and merges the back sides in after their fronts.</summary>
/// <param name="Scanner">The scanner's eSCL root.</param>
/// <param name="Settings">Scan settings; the source must be the feeder.</param>
/// <param name="RotateBacks180">
/// True when the stack was turned over its short edge, which leaves the backs upside down; false when
/// it was turned like the pages of a book (over the long edge).
/// </param>
/// <param name="Options">
/// Post-processing. Blank pages (typically the empty backs of one-sided sheets) are removed among both
/// the fronts and the backs, but only after merging, so the pairs do not shift.
/// </param>
public sealed record ScanDuplexBacksCommand(Uri Scanner, ScanSettings Settings, bool RotateBacks180, ScanOptions? Options = null) : IRequest<ScanResult>, IChangesDocument;

/// <summary>Gives up a duplex scan between the passes; the fronts stay in the document as single-sided pages.</summary>
public sealed record CancelDuplexCommand : IRequest;

/// <summary>What a scan command did.</summary>
/// <param name="PagesScanned">Pages the scanner delivered (including any removed as blank).</param>
/// <param name="Mismatch">Set when the numbers of duplex fronts and backs differed, so the user should check the order.</param>
/// <param name="BlankPagesRemoved">Pages removed because they were blank.</param>
/// <param name="PagesStraightened">Pages whose image was straightened.</param>
public sealed record ScanResult(int PagesScanned, DuplexMismatch? Mismatch = null, int BlankPagesRemoved = 0, int PagesStraightened = 0);

/// <summary>Handles the scan commands: runs the job, stores the images and adds the pages to the document.</summary>
/// <remarks>
/// Pages are stored on disk and post-processed outside <see cref="IDocumentSession.Lock"/>; the lock is
/// taken only for the moment a page enters the document. A <see cref="DocumentChangedNotification"/>
/// after every page lets the user watch the document grow while the feeder runs.
/// </remarks>
internal sealed class ScanCommandHandlers(
    IScannerClient scanner,
    IPageStore store,
    IDocumentSession session,
    PagePostProcessor postProcessor,
    DocumentHistory history,
    IPublisher publisher) :
    IRequestHandler<ScanPagesCommand, ScanResult>,
    IRequestHandler<ScanDuplexFrontsCommand, ScanResult>,
    IRequestHandler<ScanDuplexBacksCommand, ScanResult>,
    IRequestHandler<CancelDuplexCommand>
{
    /// <summary>
    /// Scans in one job and appends each page to the document as it arrives. With one-pass duplex the
    /// pages already come in reading order (front, back, front, …), so no merging is needed.
    /// </summary>
    /// <param name="request">Scanner, settings and options.</param>
    /// <param name="cancellationToken">Stops the scan; pages already added stay in the document.</param>
    /// <returns>The number of pages scanned, removed as blank and straightened.</returns>
    /// <exception cref="DomainException">The scanner is not ready, the feeder is empty, or the job failed.</exception>
    public async Task<ScanResult> Handle(ScanPagesCommand request, CancellationToken cancellationToken)
    {
        var options = request.Options ?? ScanOptions.None;
        var fromFeeder = request.Settings.Source == ScanSource.Feeder;
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);

        int count = 0, removed = 0, straightened = 0;
        await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
        {
            count++;
            // Count delivered pages, not kept ones: the even ones are backs even if a blank page was dropped.
            if (request.Settings.Duplex && request.RotateBacks180 && count % 2 == 0) page.Rotate(180);
            // Blank pages are only dropped from the feeder; a page on the glass was put there on purpose.
            var result = await ProcessOrDiscardAsync(page, options, allowRemove: fromFeeder, cancellationToken);
            if (result.Removed)
            {
                removed++;
                continue;
            }
            if (result.Straightened) straightened++;

            lock (session.Lock) session.Document.Add(page);
            await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        }
        return new ScanResult(count, BlankPagesRemoved: removed, PagesStraightened: straightened);
    }

    /// <summary>Starts a duplex batch and adds each front side to the document as it arrives.</summary>
    /// <param name="request">Scanner, settings and options.</param>
    /// <param name="cancellationToken">
    /// Stops the scan. The fronts scanned so far stay in the document and in the pending batch, so the
    /// user can still scan their backs or cancel the duplex scan.
    /// </param>
    /// <returns>The number of fronts scanned and straightened; never any removed.</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.DuplexNeedsFeeder"/> for the glass, or the scanner is not ready or the job failed.
    /// </exception>
    public async Task<ScanResult> Handle(ScanDuplexFrontsCommand request, CancellationToken cancellationToken)
    {
        RequireFeeder(request.Settings);
        // Blank fronts are only removed after the backs are merged in; removing them now would break the pairs.
        var options = (request.Options ?? ScanOptions.None) with { RemoveBlankPages = false };
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);

        // Starting a batch forgets any earlier unfinished one: those fronts become single-sided pages.
        lock (session.Lock) session.Document.StartDuplexFronts();
        int count = 0, straightened = 0;
        await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
        {
            count++;
            if ((await ProcessOrDiscardAsync(page, options, allowRemove: false, cancellationToken)).Straightened) straightened++;
            lock (session.Lock) session.Document.AddDuplexFront(page);
            await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        }
        return new ScanResult(count, PagesStraightened: straightened);
    }

    /// <summary>
    /// Scans the turned-over stack, merges each back side in right after its front, and then removes
    /// blank pages when asked.
    /// </summary>
    /// <param name="request">Scanner, settings, orientation of the turned stack, and options.</param>
    /// <param name="cancellationToken">
    /// Stops the scan. Nothing is merged then: the backs scanned so far are deleted and the fronts keep
    /// waiting, so the backs can simply be scanned again.
    /// </param>
    /// <returns>The number of backs scanned, any front/back mismatch, and the pages removed and straightened.</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.DuplexNeedsFeeder"/> for the glass, <see cref="ErrorCode.ScanFrontsFirst"/>
    /// without pending fronts, <see cref="ErrorCode.NoBacksScanned"/> when the job delivered nothing,
    /// or the scanner is not ready or the job failed.
    /// </exception>
    public async Task<ScanResult> Handle(ScanDuplexBacksCommand request, CancellationToken cancellationToken)
    {
        RequireFeeder(request.Settings);
        var options = request.Options ?? ScanOptions.None;
        List<Guid> fronts;
        lock (session.Lock)
        {
            // Check before scanning, so the user does not feed the whole stack for nothing.
            if (!session.Document.IsAwaitingDuplexBacks) throw new DomainException(ErrorCode.ScanFrontsFirst);
            fronts = session.Document.PendingDuplexFronts.ToList();
        }
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);

        // Backs are merged only when all of them are in, because their order is reversed: the turned
        // stack feeds the last sheet first, so the first back delivered belongs to the last front.
        var backs = new List<ScannedPage>();
        var straightened = 0;
        try
        {
            await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
            {
                backs.Add(page);
                // Turn before reading which way up it is, so "turn pages upright" sees the back as it will be shown.
                if (request.RotateBacks180) page.Rotate(180);
                // Straighten now, while the page is not yet shared; blank removal waits for the merge.
                var result = await postProcessor.ProcessAsync(page, options with { RemoveBlankPages = false }, allowRemove: false, cancellationToken);
                if (result.Straightened) straightened++;
            }
        }
        catch
        {
            // Cancelled or failed half way: the fronts stay, so the backs can be scanned again.
            foreach (var back in backs) store.Delete(back.ImagePath);
            throw;
        }

        DuplexMismatch? mismatch;
        try
        {
            lock (session.Lock) mismatch = session.Document.MergeDuplexBacks(backs, backsAreReversed: true, rotateBacks180: false);
        }
        catch
        {
            // The batch was cancelled meanwhile (or the merge refused): the backs belong nowhere.
            foreach (var back in backs) store.Delete(back.ImagePath);
            throw;
        }

        // From here on the merge has happened and must be reported to the UI, so cancellation is no
        // longer honoured: stopping half way through blank removal would leave a confusing state.
        var removed = options.RemoveBlankPages
            ? await RemoveBlankPagesAsync(fronts.Concat(backs.Select(b => b.Id)).ToList(), CancellationToken.None)
            : 0;

        await publisher.Publish(DocumentChangedNotification.Instance, CancellationToken.None);
        return new ScanResult(backs.Count, mismatch, removed, straightened);
    }

    /// <summary>
    /// Post-processes a page that is not in the document yet, deleting its image if that fails or is
    /// cancelled: nobody else knows the file, so it would otherwise stay on disk until the next start.
    /// </summary>
    private async Task<PostProcessResult> ProcessOrDiscardAsync(ScannedPage page, ScanOptions options, bool allowRemove, CancellationToken cancellationToken)
    {
        try
        {
            return await postProcessor.ProcessAsync(page, options, allowRemove, cancellationToken);
        }
        catch
        {
            store.Delete(page.ImagePath);
            throw;
        }
    }

    /// <summary>Removes the blank ones among <paramref name="pageIds"/> (typically empty backs of one-sided sheets).</summary>
    /// <param name="pageIds">The pages of the duplex batch: fronts and backs.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>The number of pages removed.</returns>
    /// <remarks>
    /// The lock is taken per page and released during the slow analysis, so the user may delete a page
    /// meanwhile; such pages are skipped.
    /// </remarks>
    private async Task<int> RemoveBlankPagesAsync(IReadOnlyList<Guid> pageIds, CancellationToken cancellationToken)
    {
        var removed = 0;
        foreach (var id in pageIds)
        {
            ScannedPage? page;
            lock (session.Lock) page = session.Document.Pages.FirstOrDefault(p => p.Id == id);
            if (page is null) continue;

            if (!(await postProcessor.AnalyzeAsync(page, cancellationToken)).IsBlank) continue;
            lock (session.Lock) session.Document.Remove(id);
            history.Release(page.ImagePath); // undo can bring the page back, so its image stays while a state shows it
            removed++;
        }
        return removed;
    }

    /// <summary>Ends the pending duplex batch; the fronts stay in the document as single-sided pages.</summary>
    /// <param name="request">The command (no data).</param>
    /// <param name="cancellationToken">Cancels publishing the change notification.</param>
    public async Task Handle(CancelDuplexCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.CancelDuplex();
        await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
    }

    /// <summary>Runs the scan job and saves every delivered image to the page store as a new page.</summary>
    /// <param name="scannerUri">The scanner's eSCL root.</param>
    /// <param name="settings">The job's settings; their resolution becomes the page's resolution.</param>
    /// <param name="cancellationToken">Stops the job on the scanner.</param>
    /// <returns>The pages in scan order, not yet in the document.</returns>
    private async IAsyncEnumerable<ScannedPage> ScanToStoreAsync(
        Uri scannerUri,
        ScanSettings settings,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var count = 0;
        await foreach (var image in scanner.ScanAsync(scannerUri, settings, cancellationToken))
        {
            var path = await store.SaveAsync(image, cancellationToken);
            yield return new ScannedPage(Guid.NewGuid(), path, settings.Resolution);
            // Runs when the caller asks for the next page, i.e. after it has taken this one into the
            // document, so the progress count and the document never disagree.
            await publisher.Publish(new ScanProgressNotification(++count), cancellationToken);
        }
    }

    /// <summary>Waits for the scanner to be idle and checks the feeder (see <see cref="ScannerReadiness.EnsureReadyAsync"/>).</summary>
    private Task EnsureReadyAsync(Uri scannerUri, ScanSettings settings, CancellationToken cancellationToken) =>
        scanner.EnsureReadyAsync(scannerUri, settings.Source, cancellationToken);

    /// <summary>Duplex needs the feeder: the paper is turned between the passes, which the glass cannot do in one go.</summary>
    /// <exception cref="DomainException"><see cref="ErrorCode.DuplexNeedsFeeder"/> for any other source.</exception>
    private static void RequireFeeder(ScanSettings settings)
    {
        if (settings.Source != ScanSource.Feeder)
            throw new DomainException(ErrorCode.DuplexNeedsFeeder);
    }
}
