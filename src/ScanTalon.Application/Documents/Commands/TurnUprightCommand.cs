using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Scanning;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Turns pages whose text lies upside down or sideways, judged by reading it.</summary>
/// <param name="Language">The OCR language to read with.</param>
/// <param name="PageIds">The pages to check; null for every page.</param>
/// <returns>The number of pages turned.</returns>
/// <remarks>For a stack fed in partly the wrong way round, or a scan without "Turn pages upright".</remarks>
public sealed record TurnUprightCommand(string Language, IReadOnlyList<Guid>? PageIds = null) : IRequest<int>, IChangesDocument;

/// <summary>Handles <see cref="TurnUprightCommand"/> page by page, reporting progress.</summary>
internal sealed class TurnUprightHandler(IDocumentSession session, PagePostProcessor postProcessor, IPublisher publisher)
    : IRequestHandler<TurnUprightCommand, int>
{
    /// <summary>Checks each page and turns those that need it.</summary>
    /// <param name="request">The language and the pages.</param>
    /// <param name="cancellationToken">Cancels between pages; pages already turned stay turned.</param>
    /// <returns>The number of pages turned.</returns>
    public async Task<int> Handle(TurnUprightCommand request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock)
            pages = session.Document.Pages.Where(p => request.PageIds is null || request.PageIds.Contains(p.Id)).ToList();

        var turned = 0;
        try
        {
            for (var i = 0; i < pages.Count; i++)
            {
                await publisher.Publish(new ExportProgressNotification(i + 1, pages.Count, ExportStage.TurningUpright), cancellationToken);
                if (await postProcessor.TurnUprightAsync(pages[i], request.Language, cancellationToken)) turned++;
            }
        }
        finally
        {
            if (turned > 0) await publisher.Publish(DocumentChangedNotification.Instance, CancellationToken.None);
        }
        return turned;
    }
}
