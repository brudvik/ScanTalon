using ScanTalon.Application.Abstractions;

using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Adds pictures and the pages of PDFs to the end of the document.</summary>
/// <param name="Paths">The files, in the order their pages are added.</param>
/// <returns>The number of pages added.</returns>
public sealed record ImportFilesCommand(IReadOnlyList<string> Paths) : IRequest<int>;

/// <summary>Handles <see cref="ImportFilesCommand"/>.</summary>
/// <remarks>
/// Each page enters the document as soon as it is read, like a scanned page, so a long PDF fills the
/// page list as it goes. When a file cannot be read, the pages of the files before it stay and the
/// error says which file it was.
/// </remarks>
internal sealed class ImportFilesHandler(IDocumentSession session, IFileImporter importer, IPageStore store, IPublisher publisher)
    : IRequestHandler<ImportFilesCommand, int>
{
    /// <summary>Reads the files and adds their pages.</summary>
    /// <param name="request">The files.</param>
    /// <param name="cancellationToken">Cancels between pages; pages already added stay.</param>
    /// <returns>The number of pages added.</returns>
    public async Task<int> Handle(ImportFilesCommand request, CancellationToken cancellationToken)
    {
        var added = 0;
        foreach (var path in request.Paths)
        {
            var images = await importer.ImportAsync(path, store.NewPath, cancellationToken);
            foreach (var image in images)
            {
                var page = new ScannedPage(Guid.NewGuid(), image.Path, Math.Max(1, image.Resolution));
                lock (session.Lock) session.Document.Add(page);
                added++;
            }
            await publisher.Publish(DocumentChangedNotification.Instance, cancellationToken);
        }
        return added;
    }
}
