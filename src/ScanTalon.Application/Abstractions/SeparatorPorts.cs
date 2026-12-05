namespace ScanTalon.Application.Abstractions;

/// <summary>
/// The separator sheets that split a scanned stack into several files: printing one, and recognizing
/// one among the scanned pages.
/// </summary>
/// <remarks>
/// A separator sheet carries a QR code with a fixed content that only this app writes, so an invoice
/// or a letter with a QR code of its own is never mistaken for one.
/// </remarks>
public interface ISeparatorSheets
{
    /// <summary>Whether the scanned image is a separator sheet.</summary>
    /// <param name="imagePath">The page's image file.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>True when the page carries the separator code.</returns>
    Task<bool> IsSeparatorAsync(string imagePath, CancellationToken cancellationToken);

    /// <summary>Writes a printable separator sheet as an A4 PDF.</summary>
    /// <param name="path">The PDF to write.</param>
    /// <param name="title">The heading printed on the sheet, in the user's language.</param>
    /// <param name="instructions">How to use the sheet, printed under the code, in the user's language.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    Task WriteAsync(string path, string title, string instructions, CancellationToken cancellationToken);
}
