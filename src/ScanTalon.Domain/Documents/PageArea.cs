namespace ScanTalon.Domain.Documents;

/// <summary>
/// A part of a page that the user marked, in fractions (0–1) of the page's width and height: the part
/// to keep when cropping, or the part to wipe clean when erasing.
/// </summary>
/// <param name="Left">Distance of the left edge from the left side of the page.</param>
/// <param name="Top">Distance of the top edge from the top of the page.</param>
/// <param name="Width">Width of the area.</param>
/// <param name="Height">Height of the area.</param>
/// <remarks>
/// Fractions rather than pixels, so the area does not depend on the size the page is shown at, nor on
/// the resolution it was scanned at. The user marks the area on the page as shown, that is turned by
/// the page's rotation; <see cref="InImage"/> turns it back into the stored image's own orientation.
/// </remarks>
public sealed record PageArea(double Left, double Top, double Width, double Height)
{
    /// <summary>Smallest side of a marking: 2 % of the page, so a click without a drag changes nothing by mistake.</summary>
    public const double MinimumSide = 0.02;

    /// <summary>True when the area lies on the page and is large enough (see <see cref="MinimumSide"/>).</summary>
    public bool IsValid =>
        Width >= MinimumSide && Height >= MinimumSide &&
        Left >= 0 && Top >= 0 && Left + Width <= 1 + 1e-9 && Top + Height <= 1 + 1e-9;

    /// <summary>True when the area is (nearly) the whole page, so cropping would change nothing.</summary>
    public bool IsWholePage => Width > 0.995 && Height > 0.995;

    /// <summary>
    /// The same area in the stored image, which is shown turned clockwise by <paramref name="rotation"/>.
    /// </summary>
    /// <param name="rotation">The page's rotation: 0, 90, 180 or 270.</param>
    /// <returns>The area in fractions of the stored image.</returns>
    /// <remarks>
    /// Turning an image clockwise by 90° moves its point (x, y) to (1 − y, x) on screen; this undoes that
    /// for each quarter turn. Width and height swap for 90 and 270.
    /// </remarks>
    public PageArea InImage(int rotation) => (((rotation % 360) + 360) % 360) switch
    {
        90 => new PageArea(Top, 1 - Left - Width, Height, Width),
        180 => new PageArea(1 - Left - Width, 1 - Top - Height, Width, Height),
        270 => new PageArea(1 - Top - Height, Left, Height, Width),
        _ => this
    };
}
