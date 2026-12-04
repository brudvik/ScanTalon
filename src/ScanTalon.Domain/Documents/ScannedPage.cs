namespace ScanTalon.Domain.Documents;

/// <summary>
/// One scanned image in the document.
/// </summary>
/// <remarks>
/// The image bytes live in a page store on disk (see <c>IPageStore</c>); the page only references
/// the file. Rotation is kept as a number rather than applied to the pixels, so turning a page is
/// instant and lossless: the PDF export and the thumbnails apply it when drawing.
/// </remarks>
public sealed class ScannedPage
{
    /// <summary>Creates a page for an image that is already in the page store.</summary>
    /// <param name="id">Identity of the page for its whole life, also across image replacements.</param>
    /// <param name="imagePath">The JPEG file in the page store.</param>
    /// <param name="resolution">Dots per inch the page was scanned at; gives the physical page size in the PDF.</param>
    /// <param name="rotation">Clockwise rotation in degrees; a multiple of 90 (any sign or size, it is normalised to 0–270).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="resolution"/> is zero or negative.</exception>
    /// <exception cref="DomainException"><see cref="ErrorCode.RotationNotRightAngle"/> unless <paramref name="rotation"/> is a multiple of 90.</exception>
    public ScannedPage(Guid id, string imagePath, int resolution, int rotation = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(resolution);
        Id = id;
        ImagePath = imagePath;
        Resolution = resolution;
        Rotation = Normalize(rotation);
    }

    /// <summary>Identity of the page.</summary>
    public Guid Id { get; }

    /// <summary>The image file; changes when the image is replaced (see <see cref="ReplaceImage"/>).</summary>
    public string ImagePath { get; private set; }

    /// <summary>Dots per inch the page was scanned at.</summary>
    public int Resolution { get; }

    /// <summary>Clockwise rotation in degrees: 0, 90, 180 or 270.</summary>
    public int Rotation { get; private set; }

    /// <summary>
    /// Points the page at a new image of the same page, e.g. a straightened copy. The resolution
    /// and rotation stay as they are, so the new image must have the same orientation.
    /// </summary>
    /// <param name="imagePath">The new image file in the page store.</param>
    /// <returns>The previous image file, so the caller can delete it.</returns>
    /// <exception cref="ArgumentException"><paramref name="imagePath"/> is null, empty or white space.</exception>
    public string ReplaceImage(string imagePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        var old = ImagePath;
        ImagePath = imagePath;
        return old;
    }

    /// <summary>Turns the page further by <paramref name="degrees"/> (negative is counter-clockwise).</summary>
    /// <param name="degrees">Clockwise degrees to add to the current rotation.</param>
    /// <exception cref="DomainException"><see cref="ErrorCode.RotationNotRightAngle"/> unless a multiple of 90.</exception>
    public void Rotate(int degrees) => Rotation = Normalize(Rotation + degrees);

    /// <summary>Brings any multiple of 90 into the range 0–270.</summary>
    private static int Normalize(int degrees)
    {
        if (degrees % 90 != 0) throw new DomainException(ErrorCode.RotationNotRightAngle);
        return ((degrees % 360) + 360) % 360;
    }
}
