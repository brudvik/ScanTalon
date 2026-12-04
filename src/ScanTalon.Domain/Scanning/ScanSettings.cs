namespace ScanTalon.Domain.Scanning;

public enum ScanSource
{
    Platen,
    Feeder
}

public enum ColorMode
{
    Color,
    Grayscale
}

public enum ScanIntent
{
    Document,
    TextAndGraphic,
    Photo,
    Preview
}

/// <summary>
/// A rectangle on the scanner, in eSCL units (1/300 inch), origin top-left.
/// </summary>
public readonly record struct ScanRegion(int X, int Y, int Width, int Height)
{
    public const int UnitsPerInch = 300;

    public static ScanRegion FromMillimeters(double x, double y, double width, double height) =>
        new(ToUnits(x), ToUnits(y), ToUnits(width), ToUnits(height));

    public static int ToUnits(double millimeters) => (int)Math.Round(millimeters / 25.4 * UnitsPerInch);

    public ScanRegion ClampTo(int maxWidth, int maxHeight, int minSize = 8)
    {
        var x = Math.Clamp(X, 0, Math.Max(0, maxWidth - minSize));
        var y = Math.Clamp(Y, 0, Math.Max(0, maxHeight - minSize));
        var w = Math.Clamp(Width, minSize, maxWidth - x);
        var h = Math.Clamp(Height, minSize, maxHeight - y);
        return new ScanRegion(x, y, w, h);
    }
}

public sealed record ScanSettings(
    ScanSource Source,
    ColorMode ColorMode,
    int Resolution,
    ScanIntent Intent,
    ScanRegion Region)
{
    public static ScanSettings Preview(ScanRegion fullPlaten) =>
        new(ScanSource.Platen, ColorMode.Color, 75, ScanIntent.Preview, fullPlaten);
}
