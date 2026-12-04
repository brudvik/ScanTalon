using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Scanning;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Straightens a page that was scanned slightly crooked.</summary>
public sealed record StraightenPageCommand(Guid PageId) : IRequest<StraightenResult>;

/// <param name="Degrees">How far the page was turned; 0 when it was already straight (or the angle could not be found).</param>
public sealed record StraightenResult(double Degrees);

internal sealed class StraightenPageHandler(IDocumentSession session, PagePostProcessor postProcessor, IPublisher publisher)
    : IRequestHandler<StraightenPageCommand, StraightenResult>
{
    public async Task<StraightenResult> Handle(StraightenPageCommand request, CancellationToken cancellationToken)
    {
        ScannedPage page;
        lock (session.Lock) page = session.Document.Get(request.PageId);

        var analysis = await postProcessor.AnalyzeAsync(page, cancellationToken);
        var degrees = await postProcessor.StraightenAsync(page, analysis, cancellationToken);
        if (degrees != 0) await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        return new StraightenResult(degrees);
    }
}
