namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Decides whether a page is blank. Deliberately cautious: keeping a blank page costs a click,
/// throwing away a page with a signature on it costs much more.
/// </summary>
/// <remarks>
/// Works on an image of about 100 dpi. Ink is a pixel clearly darker than the paper, so faint
/// show-through from the other side does not count. Isolated specks (dust, noise) are ignored by
/// only counting ink pixels that touch other ink. The page is blank when what is left is less than
/// a short word.
/// </remarks>
internal static class BlankPageDetector
{
    /// <summary>Ink must be at most this share of the paper's brightness.</summary>
    public const double InkLevel = 0.6;

    /// <summary>Ink pixels that may remain on a blank page. A single short word at ~100 dpi is several hundred.</summary>
    public const int MaxInkPixels = 120;

    public static bool IsBlank(GrayImage image) => CountInk(image) <= MaxInkPixels;

    public static int CountInk(GrayImage image)
    {
        var area = image.Inner(0.04);
        if (area.Area == 0) return 0;
        var threshold = (int)(image.PaperLevel(area) * InkLevel);

        var ink = 0;
        for (var y = Math.Max(area.Top, 1); y < Math.Min(area.Bottom, image.Height - 1); y++)
        for (var x = Math.Max(area.Left, 1); x < Math.Min(area.Right, image.Width - 1); x++)
        {
            if (image[x, y] >= threshold) continue;
            if (InkNeighbours(image, x, y, threshold) >= 2) ink++;
        }
        return ink;
    }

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
