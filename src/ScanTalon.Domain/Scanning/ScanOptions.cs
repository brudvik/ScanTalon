namespace ScanTalon.Domain.Scanning;

/// <summary>What to do with pages after they are scanned.</summary>
/// <param name="RemoveBlankPages">
/// Drop blank pages. Only applied to the feeder: a page put on the glass is always wanted. In two-pass
/// duplex blank pages are removed only after the backs are merged in, so the front/back pairs do not shift.
/// </param>
/// <param name="Straighten">Straighten pages that were fed in slightly skewed.</param>
/// <param name="UprightLanguage">
/// Turn pages whose text lies upside down or sideways, judged by reading it in this OCR language; null
/// to leave the pages as they come.
/// </param>
public sealed record ScanOptions(bool RemoveBlankPages = false, bool Straighten = false, string? UprightLanguage = null)
{
    /// <summary>No post-processing: every page is kept exactly as the scanner delivered it.</summary>
    public static ScanOptions None { get; } = new();

    /// <summary>
    /// Smallest skew, in degrees, that is corrected. Below it the page looks straight to the eye, and
    /// rotating would only cost a lossy JPEG re-encode and slightly soften the text.
    /// </summary>
    public const double MinStraightenDegrees = 0.3;

    /// <summary>
    /// Largest skew, in degrees, that is corrected. A sheet does not slip further than this in the
    /// feeder, so a larger angle is more likely a mis-measurement (or a page that is tilted on purpose).
    /// </summary>
    public const double MaxStraightenDegrees = 10;

    /// <summary>Whether a measured skew is in the range that is corrected.</summary>
    /// <param name="skewDegrees">The measured skew; the sign (direction) does not matter.</param>
    /// <returns>True when |<paramref name="skewDegrees"/>| lies between <see cref="MinStraightenDegrees"/> and <see cref="MaxStraightenDegrees"/>.</returns>
    public static bool WorthStraightening(double skewDegrees) =>
        Math.Abs(skewDegrees) is >= MinStraightenDegrees and <= MaxStraightenDegrees;
}

/// <summary>How a page is cleaned up (see the "Clean up" commands).</summary>
public enum CleanupMode
{
    /// <summary>
    /// The paper is made white and the ink dark, keeping colours: grey or yellowed paper, faint pencil and
    /// show-through become crisp, and the file is smaller because white compresses well.
    /// </summary>
    WhitenPaper,

    /// <summary>
    /// Only black and white, decided by the surroundings of each point, so text on shaded or uneven paper
    /// stays readable. Best for text documents meant to be printed or faxed; photos lose their tones.
    /// </summary>
    BlackAndWhite
}
