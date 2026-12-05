using ScanTalon.Application.Abstractions;

using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Commands;

/// <summary>Adds pictures and the pages of PDFs to the end of the document.</summary>
/// <param name="Paths">The files, in the order their pages are added.</param>
/// <returns>The number of pages added.</returns>
public sealed record ImportFilesCommand(IReadOnlyList<string> Paths) : IRequest<int>, IChangesDocument;

/// <summary>Handles <see cref="ImportFilesCommand"/>.</summary>
/// <remarks>
/// The pages of each file enter the document together once the file is read. When a file cannot be
/// read, or the import is cancelled, the pages of the files before it stay, the images already made
/// from that file are deleted, and the error says which file it was.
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
            var written = new List<string>();
            IReadOnlyList<ImportedImage> images;
            try
            {
                images = await importer.ImportAsync(path, () =>
                {
                    var target = store.NewPath();
                    written.Add(target);
                    return target;
                }, cancellationToken);
            }
            catch
            {
                foreach (var target in written) store.Delete(target);
                throw;
            }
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
