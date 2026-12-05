namespace ScanTalon.Domain.Scanning;

/// <summary>Where the paper is scanned from (eSCL <c>InputSource</c>).</summary>
public enum ScanSource
{
    /// <summary>The flatbed glass: one page per job.</summary>
    Platen,

    /// <summary>
    /// The automatic document feeder: every loaded sheet in one job. Single-sided on many scanners;
    /// some scan both sides in one pass (<see cref="InputCapabilities.SupportsDuplex"/>).
    /// </summary>
    Feeder
}

/// <summary>The colour mode of the scan (eSCL <c>ColorMode</c>: <c>RGB24</c> or <c>Grayscale8</c>).</summary>
public enum ColorMode
{
    /// <summary>24-bit colour.</summary>
    Color,

    /// <summary>8-bit grayscale; smaller files, enough for most text documents.</summary>
    Grayscale
}

/// <summary>
/// What the scan is for (eSCL <c>Intent</c>). The scanner uses it to tune its image processing,
/// e.g. sharper text for documents or smoother tones for photos.
/// </summary>
public enum ScanIntent
{
    /// <summary>Text documents.</summary>
    Document,

    /// <summary>Mixed text and pictures, e.g. brochures.</summary>
    TextAndGraphic,

    /// <summary>Photographs.</summary>
    Photo,

    /// <summary>A quick low-resolution overview of the glass, used to pick the scan area.</summary>
    Preview
}

/// <summary>
/// A rectangle on the scanner, in eSCL units (1/300 inch), origin top-left.
/// </summary>
/// <param name="X">Distance from the left edge.</param>
/// <param name="Y">Distance from the top edge.</param>
/// <param name="Width">Width of the rectangle.</param>
/// <param name="Height">Height of the rectangle.</param>
/// <remarks>
/// eSCL always uses <c>escl:ThreeHundredthsOfInches</c> for regions, regardless of the resolution
/// the image is scanned at; so do the capabilities' minimum and maximum sizes.
/// </remarks>
public readonly record struct ScanRegion(int X, int Y, int Width, int Height)
{
    /// <summary>Region units per inch, fixed by the eSCL protocol.</summary>
    public const int UnitsPerInch = 300;

    /// <summary>Creates a region from millimetres, rounding each value to the nearest unit.</summary>
    /// <param name="x">Distance from the left edge in millimetres.</param>
    /// <param name="y">Distance from the top edge in millimetres.</param>
    /// <param name="width">Width in millimetres.</param>
    /// <param name="height">Height in millimetres.</param>
    /// <returns>The region in 1/300 inch.</returns>
    public static ScanRegion FromMillimeters(double x, double y, double width, double height) =>
        new(ToUnits(x), ToUnits(y), ToUnits(width), ToUnits(height));

    /// <summary>Converts millimetres to region units (1/300 inch), rounded to the nearest unit.</summary>
    /// <param name="millimeters">The length in millimetres.</param>
    /// <returns>The length in 1/300 inch.</returns>
    public static int ToUnits(double millimeters) => (int)Math.Round(millimeters / 25.4 * UnitsPerInch);

    /// <summary>
    /// Moves and shrinks the region so it lies inside a scan area of <paramref name="maxWidth"/> ×
    /// <paramref name="maxHeight"/> and is at least <paramref name="minSize"/> in each direction.
    /// </summary>
    /// <param name="maxWidth">Width of the scan area (the source's maximum width).</param>
    /// <param name="maxHeight">Height of the scan area (the source's maximum height).</param>
    /// <param name="minSize">
    /// Smallest width and height kept; a region dragged down to nothing would be refused by the scanner
    /// (HTTP 409), so a tiny but valid area is scanned instead.
    /// </param>
    /// <returns>The clamped region.</returns>
    /// <remarks>
    /// The origin is clamped first, leaving room for <paramref name="minSize"/>; the size is then
    /// limited to what is left between the origin and the far edge.
    /// </remarks>
    public ScanRegion ClampTo(int maxWidth, int maxHeight, int minSize = 8)
    {
        var x = Math.Clamp(X, 0, Math.Max(0, maxWidth - minSize));
        var y = Math.Clamp(Y, 0, Math.Max(0, maxHeight - minSize));
        // Math.Clamp throws when min > max, which happens if the scan area itself is smaller than
        // minSize; then the whole remaining width (or height) is the best there is.
        var roomX = Math.Max(0, maxWidth - x);
        var roomY = Math.Max(0, maxHeight - y);
        var w = Math.Clamp(Width, Math.Min(minSize, roomX), roomX);
        var h = Math.Clamp(Height, Math.Min(minSize, roomY), roomY);
        return new ScanRegion(x, y, w, h);
    }
}

/// <summary>Everything the scanner needs to know to run one scan job (the body of <c>POST /eSCL/ScanJobs</c>).</summary>
/// <param name="Source">Glass or feeder.</param>
/// <param name="ColorMode">Colour or grayscale.</param>
/// <param name="Resolution">Dots per inch, both horizontally and vertically; must be one the source supports.</param>
/// <param name="Intent">What the scan is for; tunes the scanner's image processing.</param>
/// <param name="Region">The area to scan, in 1/300 inch.</param>
/// <param name="Duplex">
/// Scan both sides of every sheet in one pass (eSCL <c>Duplex</c>). Only for a feeder that reports
/// <see cref="InputCapabilities.SupportsDuplex"/>; the pages then arrive as front, back, front, back.
/// Feeders without it are scanned two-sided in two passes instead (see the duplex commands).
/// </param>
public sealed record ScanSettings(
    ScanSource Source,
    ColorMode ColorMode,
    int Resolution,
    ScanIntent Intent,
    ScanRegion Region,
    bool Duplex = false)
{
    /// <summary>Settings for a quick colour overview of the whole glass at 75 dpi.</summary>
    /// <param name="fullPlaten">The whole glass (see <see cref="InputCapabilities.FullArea"/>).</param>
    /// <returns>The preview settings.</returns>
    /// <remarks>75 dpi is the lowest resolution eSCL scanners commonly offer and is plenty to mark an area on screen.</remarks>
    public static ScanSettings Preview(ScanRegion fullPlaten) =>
        new(ScanSource.Platen, ColorMode.Color, 75, ScanIntent.Preview, fullPlaten);
}
