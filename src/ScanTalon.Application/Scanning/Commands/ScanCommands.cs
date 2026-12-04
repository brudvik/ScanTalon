using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;
using MediatR;

namespace ScanTalon.Application.Scanning.Commands;

/// <summary>Scans pages and appends them to the document. From the feeder this is every sheet loaded.</summary>
public sealed record ScanPagesCommand(Uri Scanner, ScanSettings Settings) : IRequest<ScanResult>;

/// <summary>First step of duplex: scans the front sides of the stack in the feeder.</summary>
public sealed record ScanDuplexFrontsCommand(Uri Scanner, ScanSettings Settings) : IRequest<ScanResult>;

/// <summary>Second step of duplex: scans the turned-over stack and merges the back sides in after their fronts.</summary>
public sealed record ScanDuplexBacksCommand(Uri Scanner, ScanSettings Settings, bool RotateBacks180) : IRequest<ScanResult>;

public sealed record CancelDuplexCommand : IRequest;

public sealed record ScanResult(int PagesScanned, string? Warning = null);

internal sealed class ScanCommandHandlers(
    IScannerClient scanner,
    IPageStore store,
    IDocumentSession session,
    IPublisher publisher) :
    IRequestHandler<ScanPagesCommand, ScanResult>,
    IRequestHandler<ScanDuplexFrontsCommand, ScanResult>,
    IRequestHandler<ScanDuplexBacksCommand, ScanResult>,
    IRequestHandler<CancelDuplexCommand>
{
    public async Task<ScanResult> Handle(ScanPagesCommand request, CancellationToken cancellationToken)
    {
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);
        var count = 0;
        await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
        {
            lock (session.Lock) session.Document.Add(page);
            count++;
            await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        }
        return new ScanResult(count);
    }

    public async Task<ScanResult> Handle(ScanDuplexFrontsCommand request, CancellationToken cancellationToken)
    {
        RequireFeeder(request.Settings);
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);

        lock (session.Lock) session.Document.StartDuplexFronts();
        var count = 0;
        await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
        {
            lock (session.Lock) session.Document.AddDuplexFront(page);
            count++;
            await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        }
        return new ScanResult(count);
    }

    public async Task<ScanResult> Handle(ScanDuplexBacksCommand request, CancellationToken cancellationToken)
    {
        RequireFeeder(request.Settings);
        lock (session.Lock)
        {
            if (!session.Document.IsAwaitingDuplexBacks) throw new DomainException("Skann forsidene først.");
        }
        await EnsureReadyAsync(request.Scanner, request.Settings, cancellationToken);

        // Backs are merged only when all of them are in, because their order is reversed.
        var backs = new List<ScannedPage>();
        try
        {
            await foreach (var page in ScanToStoreAsync(request.Scanner, request.Settings, cancellationToken))
            {
                backs.Add(page);
            }

            string? warning;
            lock (session.Lock) warning = session.Document.MergeDuplexBacks(backs, backsAreReversed: true, request.RotateBacks180);
            await publisher.Publish(DocumentChangedNotification.Instance, CancellationToken.None);
            return new ScanResult(backs.Count, warning);
        }
        catch
        {
            // Cancelled or failed half way: the fronts stay, so the backs can be scanned again.
            foreach (var back in backs) store.Delete(back.ImagePath);
            throw;
        }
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
