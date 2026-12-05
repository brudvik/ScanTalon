namespace ScanTalon.Application.Abstractions;

/// <summary>What flattening a page came to.</summary>
public enum FlattenOutcome
{
    /// <summary>The lines were bent, and a flattened copy was written.</summary>
    Flattened,

    /// <summary>The lines are straight already; nothing was written.</summary>
    AlreadyFlat,

    /// <summary>Too few lines of text to see the shape of the page (a photo, a page with a few words); nothing was written.</summary>
    NotEnoughText
}

/// <summary>
/// Pulls a curved page flat, such as a book or a thick booklet on the glass whose lines bend towards the
/// spine, using the text lines the page's recognised words make up.
/// </summary>
public interface IPageFlattener
{
    /// <summary>Writes a flattened copy of the image when its text lines are bent.</summary>
    /// <param name="sourcePath">The scanned image; left unchanged.</param>
    /// <param name="targetPath">Where to write the flattened JPEG, in the same orientation as the source.</param>
    /// <param name="rotation">The page's rotation (clockwise quarter turns, in degrees), which the text's coordinates are in.</param>
    /// <param name="text">The text recognised on the page as shown.</param>
    /// <param name="resolution">The scan resolution in dpi, written into the JPEG.</param>
    /// <param name="cancellationToken">Cancels the work; nothing is written then.</param>
    Task<FlattenOutcome> FlattenAsync(string sourcePath, string targetPath, int rotation, RecognizedText text, int resolution, CancellationToken cancellationToken);
}
