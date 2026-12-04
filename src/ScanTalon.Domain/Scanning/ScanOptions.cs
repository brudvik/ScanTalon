namespace ScanTalon.Domain.Scanning;

/// <summary>What to do with pages after they are scanned.</summary>
/// <param name="RemoveBlankPages">Drop blank pages. Only for the feeder: a page put on the glass is always wanted.</param>
/// <param name="Straighten">Straighten pages that were fed in slightly skewed.</param>
public sealed record ScanOptions(bool RemoveBlankPages = false, bool Straighten = false)
{
    public static ScanOptions None { get; } = new();

    /// <summary>Skew below this is not worth a re-encoded image; above <see cref="MaxStraightenDegrees"/> it is probably on purpose.</summary>
    public const double MinStraightenDegrees = 0.3;

    public const double MaxStraightenDegrees = 10;

    public static bool WorthStraightening(double skewDegrees) =>
        Math.Abs(skewDegrees) is >= MinStraightenDegrees and <= MaxStraightenDegrees;
}
