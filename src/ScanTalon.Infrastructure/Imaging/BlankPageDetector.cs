namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Decides whether a page is blank. Deliberately cautious: keeping a blank page costs a click,
/// throwing away a page with a signature on it costs much more.
/// </summary>
/// <remarks>
/// <para>
/// Works on a grayscale image of about 100 dpi (see <see cref="WindowsPageImageProcessor.AnalysisWidth"/>).
/// A margin of 4% on every side is skipped, because scanners leave shadows and dark edges there.
/// </para>
/// <para>
/// Ink is a pixel darker than <see cref="InkLevel"/> (60%) of the paper's brightness, where the paper level
/// is the 95th percentile of the page (<see cref="GrayImage.PaperLevel"/>). Measuring relative to the paper
/// copes with grey or yellowed paper, and the clear gap means faint show-through from the other side does
/// not count as ink.
/// </para>
/// <para>
/// Isolated specks (dust, sensor noise) are ignored by only counting ink pixels with at least two ink
/// neighbours. The page is blank when at most <see cref="MaxInkPixels"/> such pixels remain: less than a
/// short word.
/// </para>
/// </remarks>
internal static class BlankPageDetector
{
    /// <summary>Ink must be at most this share of the paper's brightness. Also used by <see cref="SkewDetector"/>.</summary>
    public const double InkLevel = 0.6;

    /// <summary>Ink pixels that may remain on a blank page. A single short word at ~100 dpi is several hundred.</summary>
    public const int MaxInkPixels = 120;

    /// <summary>Whether the page has (almost) no ink on it.</summary>
    /// <param name="image">The page at about 100 dpi.</param>
    /// <returns><see langword="true"/> when at most <see cref="MaxInkPixels"/> connected ink pixels were found.</returns>
    public static bool IsBlank(GrayImage image) => CountInk(image) <= MaxInkPixels;

    /// <summary>Counts the ink pixels inside the margins that touch at least two other ink pixels.</summary>
    /// <param name="image">The page at about 100 dpi.</param>
    /// <returns>The number of connected ink pixels; 0 for an image too small to have an inner area.</returns>
    public static int CountInk(GrayImage image)
    {
        var area = image.Inner(0.04);
        if (area.Area == 0) return 0;
        var threshold = (int)(image.PaperLevel(area) * InkLevel);

        var ink = 0;
        // Stay one pixel inside the image so InkNeighbours can look at all eight neighbours without bounds checks.
        for (var y = Math.Max(area.Top, 1); y < Math.Min(area.Bottom, image.Height - 1); y++)
        for (var x = Math.Max(area.Left, 1); x < Math.Min(area.Right, image.Width - 1); x++)
        {
            if (image[x, y] >= threshold) continue;
            // Two or more ink neighbours: part of a stroke, not a lone speck or a two-pixel dot.
            if (InkNeighbours(image, x, y, threshold) >= 2) ink++;
        }
        return ink;
    }

    /// <summary>Counts how many of the eight neighbours of (<paramref name="x"/>, <paramref name="y"/>) are ink.</summary>
    /// <remarks>The caller guarantees that the pixel is not on the image border.</remarks>
    private static int InkNeighbours(GrayImage image, int x, int y, int threshold)
    {
        var n = 0;
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
        {
            if ((dx != 0 || dy != 0) && image[x + dx, y + dy] < threshold) n++;
        }
        return n;
    }
}
