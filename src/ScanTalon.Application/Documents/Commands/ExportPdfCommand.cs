using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

public sealed record ExportPdfCommand(string Path) : IRequest<ExportPdfResult>;

public sealed record ExportPdfResult(string Path, int PageCount);

internal sealed class ExportPdfHandler(IDocumentSession session, IPdfExporter exporter)
    : IRequestHandler<ExportPdfCommand, ExportPdfResult>
{
    public async Task<ExportPdfResult> Handle(ExportPdfCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Path)) throw new DomainException("Velg hvor PDF-en skal lagres.");

        List<Domain.Documents.ScannedPage> pages;
        lock (session.Lock) pages = session.Document.Pages.ToList();
        if (pages.Count == 0) throw new DomainException("Dokumentet har ingen sider ennå.");

        await exporter.ExportAsync(pages, request.Path, cancellationToken);
        return new ExportPdfResult(request.Path, pages.Count);
    }
}
