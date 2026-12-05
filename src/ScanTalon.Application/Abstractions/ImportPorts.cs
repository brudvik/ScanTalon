namespace ScanTalon.Application.Abstractions;

/// <summary>An image made from an imported file, ready to become a page.</summary>
/// <param name="Path">The JPEG file in the page store.</param>
/// <param name="Resolution">Dots per inch, so the page keeps its physical size in a PDF.</param>
public sealed record ImportedImage(string Path, int Resolution);

/// <summary>
/// Turns files from disk (pictures and PDFs) into page images, so a document can mix scanned pages with
/// a photo from the phone or the pages of a PDF received by e-mail.
/// </summary>
public interface IFileImporter
{
    /// <summary>True for the kinds of file <see cref="ImportAsync"/> reads, judged by the extension.</summary>
    /// <param name="path">The file.</param>
    bool CanImport(string path);

    /// <summary>Reads the file into one or more page images: one per page of a PDF or a multi-page TIFF.</summary>
    /// <param name="path">The file to read.</param>
    /// <param name="newPath">Gives a fresh path in the page store for each image.</param>
    /// <param name="cancellationToken">Cancels between pages.</param>
    /// <returns>The images, in page order.</returns>
    /// <exception cref="ScanTalon.Domain.DomainException">The file is not a picture or PDF that can be read.</exception>
    Task<IReadOnlyList<ImportedImage>> ImportAsync(string path, Func<string> newPath, CancellationToken cancellationToken);
}

/// <summary>
/// Cuts the photos (or receipts, cards, …) laid side by side on the glass out of a flatbed scan, each
/// straightened, so one scan of three holiday photos gives three pictures.
/// </summary>
public interface IPhotoCropper
{
    /// <summary>Finds the items on the scanned image and writes each as its own image.</summary>
    /// <param name="imagePath">The scanned image.</param>
    /// <param name="resolution">Its resolution, recorded in the cut images.</param>
    /// <param name="newPath">Gives a fresh path in the page store for each image.</param>
    /// <param name="cancellationToken">Cancels the work; images already written are deleted by the caller.</param>
    /// <returns>The images, in reading order; empty when no separate items were found.</returns>
    Task<IReadOnlyList<string>> CropAsync(string imagePath, int resolution, Func<string> newPath, CancellationToken cancellationToken);
}
