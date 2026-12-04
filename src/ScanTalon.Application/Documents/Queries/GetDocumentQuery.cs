using ScanTalon.Application.Abstractions;
using MediatR;

namespace ScanTalon.Application.Documents.Queries;

public sealed record PageDto(Guid Id, int Number, string ImagePath, int Rotation, int Resolution);

public sealed record DocumentDto(IReadOnlyList<PageDto> Pages, bool IsAwaitingDuplexBacks, int PendingDuplexFronts);

public sealed record GetDocumentQuery : IRequest<DocumentDto>;

internal sealed class GetDocumentHandler(IDocumentSession session) : IRequestHandler<GetDocumentQuery, DocumentDto>
{
    public Task<DocumentDto> Handle(GetDocumentQuery request, CancellationToken cancellationToken)
    {
        lock (session.Lock)
        {
            var document = session.Document;
            var pages = document.Pages
                .Select((p, i) => new PageDto(p.Id, i + 1, p.ImagePath, p.Rotation, p.Resolution))
                .ToList();
            return Task.FromResult(new DocumentDto(pages, document.IsAwaitingDuplexBacks, document.PendingDuplexFronts.Count));
        }
    }
}
