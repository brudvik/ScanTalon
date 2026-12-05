using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Scanning;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Straightens a page that was scanned slightly crooked.</summary>
/// <param name="PageId">The page to straighten.</param>
/// <remarks>
/// The manual counterpart of <see cref="ScanTalon.Domain.Scanning.ScanOptions.Straighten"/>, for pages
/// scanned without it or from the glass. The same angle limits apply (see
/// <see cref="ScanTalon.Domain.Scanning.ScanOptions.WorthStraightening"/>).
/// </remarks>
public sealed record StraightenPageCommand(Guid PageId) : IRequest<StraightenResult>, IChangesDocument;

/// <summary>The outcome of <see cref="StraightenPageCommand"/>.</summary>
/// <param name="Degrees">How far the page was turned; 0 when it was already straight (or the angle could not be found).</param>
public sealed record StraightenResult(double Degrees);

/// <summary>Handles <see cref="StraightenPageCommand"/>.</summary>
internal sealed class StraightenPageHandler(IDocumentSession session, PagePostProcessor postProcessor, IPublisher publisher)
    : IRequestHandler<StraightenPageCommand, StraightenResult>
{
    /// <summary>
    /// Measures the page's skew and, when it is within the limits, replaces its image with a rotated copy.
    /// </summary>
    /// <param name="request">The page.</param>
    /// <param name="cancellationToken">Cancels the analysis or the rotation; the page then keeps its old image.</param>
    /// <returns>The angle the page was turned by; 0 when it was left alone.</returns>
    /// <exception cref="ScanTalon.Domain.DomainException"><see cref="ScanTalon.Domain.ErrorCode.PageNotFound"/> if the page was deleted.</exception>
    public async Task<StraightenResult> Handle(StraightenPageCommand request, CancellationToken cancellationToken)
    {
        // Only the lookup is done under the lock; the image work is slow and runs outside it.
        ScannedPage page;
        lock (session.Lock) page = session.Document.Get(request.PageId);

        var analysis = await postProcessor.AnalyzeAsync(page, cancellationToken);
        var degrees = await postProcessor.StraightenAsync(page, analysis, cancellationToken);
        // Nothing to redraw when the page was left alone.
        if (degrees != 0) await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        return new StraightenResult(degrees);
    }
}
