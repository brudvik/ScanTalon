using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;
using MediatR;

namespace ScanTalon.Application.Scanning.Commands;

/// <summary>Scans pages and appends them to the document. From the feeder this is every sheet loaded.</summary>
public sealed record ScanPagesCommand(Uri Scanner, ScanSettings Settings, ScanOptions? Options = null) : IRequest<ScanResult>;

/// <summary>First step of duplex: scans the front sides of the stack in the feeder.</summary>
public sealed record ScanDuplexFrontsCommand(Uri Scanner, ScanSettings Settings, ScanOptions? Options = null) : IRequest<ScanResult>;

/// <summary>Second step of duplex: scans the turned-over stack and merges the back sides in after their fronts.</summary>
public sealed record ScanDuplexBacksCommand(Uri Scanner, ScanSettings Settings, bool RotateBacks180, ScanOptions? Options = null) : IRequest<ScanResult>;

public sealed record CancelDuplexCommand : IRequest;

/// <param name="PagesScanned">Pages the scanner delivered (including any removed as blank).</param>
public sealed record ScanResult(int PagesScanned, string? Warning = null, int BlankPagesRemoved = 0, int PagesStraightened = 0);

internal sealed class ScanCommandHandlers(
    IScannerClient scanner,
    IPageStore store,
    IDocumentSession session,
    PagePostProcessor postProcessor,
    IPublisher publisher) :
    IRequestHandler<ScanPagesCommand, ScanResult>,
    IRequestHandler<ScanDuplexFrontsCommand, ScanResult>,
    IRequestHandler<ScanDuplexBacksCommand, ScanResult>,
    IRequestHandler<CancelDuplexCommand>
{
    public async Task<ScanResult> Handle(ScanPagesCommand request, CancellationToken cancellationToken)
    {
        var options = request.Options ?? ScanOptions.None;
        var fromFeeder = request.Settings.Source == ScanSource.Feeder;
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);

        int count = 0, removed = 0, straightened = 0;
        await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
        {
            count++;
            var result = await postProcessor.ProcessAsync(page, options, allowRemove: fromFeeder, cancellationToken);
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

    public async Task<ScanResult> Handle(ScanDuplexFrontsCommand request, CancellationToken cancellationToken)
    {
        RequireFeeder(request.Settings);
        // Blank fronts are only removed after the backs are merged in; removing them now would break the pairs.
        var options = (request.Options ?? ScanOptions.None) with { RemoveBlankPages = false };
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);

        lock (session.Lock) session.Document.StartDuplexFronts();
        int count = 0, straightened = 0;
        await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
        {
            count++;
            if ((await postProcessor.ProcessAsync(page, options, allowRemove: false, cancellationToken)).Straightened) straightened++;
            lock (session.Lock) session.Document.AddDuplexFront(page);
            await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        }
        return new ScanResult(count, PagesStraightened: straightened);
    }

    public async Task<ScanResult> Handle(ScanDuplexBacksCommand request, CancellationToken cancellationToken)
    {
        RequireFeeder(request.Settings);
        var options = request.Options ?? ScanOptions.None;
        List<Guid> fronts;
        lock (session.Lock)
        {
            if (!session.Document.IsAwaitingDuplexBacks) throw new DomainException("Skann forsidene først.");
            fronts = session.Document.PendingDuplexFronts.ToList();
        }
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);

        // Backs are merged only when all of them are in, because their order is reversed.
        var backs = new List<ScannedPage>();
        var straightened = 0;
        try
        {
            await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
            {
                backs.Add(page);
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

        string? warning;
        lock (session.Lock) warning = session.Document.MergeDuplexBacks(backs, backsAreReversed: true, request.RotateBacks180);

        var removed = options.RemoveBlankPages
            ? await RemoveBlankPagesAsync(fronts.Concat(backs.Select(b => b.Id)).ToList(), CancellationToken.None)
            : 0;

        await publisher.Publish(DocumentChangedNotification.Instance, CancellationToken.None);
        return new ScanResult(backs.Count, warning, removed, straightened);
    }

    /// <summary>Removes the blank ones among <paramref name="pageIds"/> (typically empty backs of one-sided sheets).</summary>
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
            store.Delete(page.ImagePath);
            removed++;
        }
        return removed;
    }

    public async Task Handle(CancelDuplexCommand request, CancellationToken cancellationToken)
    {
        lock (session.Lock) session.Document.CancelDuplex();
        await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
    }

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
            // After the caller has taken the page into the document.
            await publisher.Publish(new ScanProgressNotification(++count), cancellationToken);
        }
    }

    private Task EnsureReadyAsync(Uri scannerUri, ScanSettings settings, CancellationToken cancellationToken) =>
        scanner.EnsureReadyAsync(scannerUri, settings.Source, cancellationToken);

    private static void RequireFeeder(ScanSettings settings)
    {
        if (settings.Source != ScanSource.Feeder)
            throw new DomainException("Tosidig skanning bruker dokumentmateren.");
    }
}
