namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Cleans up scanned document images in place: white paper, or pure black and white.</summary>
/// <remarks>
/// Both work on BGRA pixels. Brightness is the BT.601 luminance, as elsewhere in the analysis.
/// </remarks>
internal static class ImageCleaner
{
    /// <summary>
    /// Stretches the levels so the paper becomes white and the darkest ink black, the same for every
    /// channel so colours keep their hue.
    /// </summary>
    /// <param name="bgra">The pixels, changed in place.</param>
    /// <remarks>
    /// The paper level is the 90th percentile of brightness, as paper covers most of a document page; the
    /// ink level the 1st percentile, but never brighter than a dark grey, so a page with only faint pencil
    /// is not blown up into noise.
    /// </remarks>
    public static void WhitenPaper(byte[] bgra)
    {
        var histogram = new int[256];
        for (var i = 0; i < bgra.Length; i += 4) histogram[Luminance(bgra, i)]++;
        var pixels = bgra.Length / 4;
        var ink = Math.Min(Percentile(histogram, pixels, 0.01), 96);
        var paper = Math.Max(Percentile(histogram, pixels, 0.90), ink + 64);

        var map = new byte[256];
        for (var v = 0; v < 256; v++)
            map[v] = (byte)Math.Clamp((v - ink) * 255 / (paper - ink), 0, 255);
        for (var i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = map[bgra[i]];
            bgra[i + 1] = map[bgra[i + 1]];
            bgra[i + 2] = map[bgra[i + 2]];
        }
    }

    /// <summary>
    /// Makes every pixel black or white: black where it is clearly darker than its surroundings (an
    /// adaptive threshold), so text stays readable on shaded paper and in the shadow along a book's fold,
    /// and black wherever it is dark in itself, so a bar, a logo or a bold heading stays solid instead of
    /// keeping only its outline (inside a large dark area the surroundings are as dark as the point).
    /// </summary>
    /// <param name="bgra">The pixels, changed in place.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="dpi">Resolution; the surroundings are about a sixth of an inch across, a few letters.</param>
    public static void BlackAndWhite(byte[] bgra, int width, int height, int dpi)
    {
        // A summed-area table gives the mean of any rectangle in constant time.
        var sums = new long[(width + 1) * (height + 1)];
        for (var y = 0; y < height; y++)
        {
            long row = 0;
            for (var x = 0; x < width; x++)
            {
                row += Luminance(bgra, (y * width + x) * 4);
                sums[(y + 1) * (width + 1) + x + 1] = sums[y * (width + 1) + x + 1] + row;
            }
        }

        var radius = Math.Max(7, dpi / 12);
        Parallel.For(0, height, y =>
        {
            int y0 = Math.Max(0, y - radius), y1 = Math.Min(height, y + radius + 1);
            for (var x = 0; x < width; x++)
            {
                int x0 = Math.Max(0, x - radius), x1 = Math.Min(width, x + radius + 1);
                var sum = sums[y1 * (width + 1) + x1] - sums[y0 * (width + 1) + x1] - sums[y1 * (width + 1) + x0] + sums[y0 * (width + 1) + x0];
                var mean = (double)sum / ((x1 - x0) * (y1 - y0));
                var at = (y * width + x) * 4;
                var lum = Luminance(bgra, at);
                // 15 % darker than the surroundings is ink; very bright points never are (paper noise).
                var ink = lum < SolidInk || (lum < mean * 0.85 && lum < 200);
                var value = (byte)(ink ? 0 : 255);
                bgra[at] = bgra[at + 1] = bgra[at + 2] = value;
            }
        });
    }

    /// <summary>
    /// Brightness below which a point is ink whatever surrounds it: darker than any paper or shadow a
    /// scanner lets through, but lighter than dark colours such as a blue bar or a red stamp.
    /// </summary>
    private const int SolidInk = 100;

    private static int Luminance(byte[] bgra, int at) => (bgra[at] * 29 + bgra[at + 1] * 150 + bgra[at + 2] * 77) >> 8;

    /// <summary>The brightness below which <paramref name="share"/> of the pixels lie.</summary>
    private static int Percentile(int[] histogram, int pixels, double share)
    {
        var target = pixels * share;
        long seen = 0;
        for (var v = 0; v < 256; v++)
        {
            seen += histogram[v];
            if (seen >= target) return v;
        }
        return 255;
    }
}
