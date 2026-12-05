using ScanTalon.Application.Abstractions;
using MediatR;

namespace ScanTalon.Application.Documents.Queries;

/// <summary>An immutable view of one page for the UI.</summary>
/// <param name="Id">The page's identity; use it in page commands.</param>
/// <param name="Number">One-based position in the document.</param>
/// <param name="ImagePath">The image file; it changes when the page is straightened, so a thumbnail cache can key on it.</param>
/// <param name="Rotation">Clockwise rotation in degrees (0, 90, 180 or 270) to apply when drawing the image.</param>
/// <param name="Resolution">Dots per inch the page was scanned at.</param>
public sealed record PageDto(Guid Id, int Number, string ImagePath, int Rotation, int Resolution);

/// <summary>An immutable snapshot of the document for the UI.</summary>
/// <param name="Pages">The pages in document order.</param>
/// <param name="IsAwaitingDuplexBacks">True between the two passes of a duplex scan; the UI then offers to scan the backs.</param>
/// <param name="PendingDuplexFronts">Fronts still waiting for their back side; tells the user how many sheets to turn.</param>
/// <param name="CanUndo">There is a change to undo.</param>
/// <param name="CanRedo">There is an undone change to do again.</param>
public sealed record DocumentDto(IReadOnlyList<PageDto> Pages, bool IsAwaitingDuplexBacks, int PendingDuplexFronts, bool CanUndo = false, bool CanRedo = false);

/// <summary>Reads the current state of the document.</summary>
/// <remarks>Usually sent in response to <see cref="DocumentChangedNotification"/>.</remarks>
public sealed record GetDocumentQuery : IRequest<DocumentDto>;

/// <summary>Handles <see cref="GetDocumentQuery"/>.</summary>
internal sealed class GetDocumentHandler(IDocumentSession session, DocumentHistory history) : IRequestHandler<GetDocumentQuery, DocumentDto>
{
    /// <summary>
    /// Copies the document into DTOs under the lock, so the UI never holds the mutable
    /// <see cref="ScanTalon.Domain.Documents.ScanDocument"/> or its pages.
    /// </summary>
    /// <param name="request">The query (no data).</param>
    /// <param name="cancellationToken">Not used; the copy is quick.</param>
    /// <returns>The snapshot.</returns>
    public Task<DocumentDto> Handle(GetDocumentQuery request, CancellationToken cancellationToken)
    {
        lock (session.Lock)
        {
            var document = session.Document;
            var pages = document.Pages
                .Select((p, i) => new PageDto(p.Id, i + 1, p.ImagePath, p.Rotation, p.Resolution))
                .ToList();
            return Task.FromResult(new DocumentDto(pages, document.IsAwaitingDuplexBacks, document.PendingDuplexFronts.Count,
                history.CanUndo, history.CanRedo));
        }
    }
}
