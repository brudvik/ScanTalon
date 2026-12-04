namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Finds how far the lines of a page are turned, by the projection-profile method: when the page is
/// turned back by the right angle, ink piles up in few rows (the text lines) and the row sums vary the most.
/// </summary>
/// <remarks>
/// <para>
/// The ink pixels are collected once; then, for each candidate angle, they are turned back and counted per
/// row. The score is the sum of the squared row counts, which is largest when the ink is concentrated in
/// a few sharp rows. The search is coarse (every 0.5° from −10° to +10°) and then fine (every 0.05° within
/// ±0.5° of the coarse best), which is far cheaper than a fine search over the whole range.
/// </para>
/// <para>
/// The best angle is only trusted when it scores at least 3% better than the page as it is
/// (<see cref="MinImprovement"/>); photos, drawings and nearly empty pages have no clear peak, and turning
/// them by a noisy guess would make them worse. In that case the answer is 0.
/// </para>
/// </remarks>
internal static class SkewDetector
{
    /// <summary>The largest skew searched for, in degrees either way. A page fed or laid more crooked than this is rare.</summary>
    public const double MaxDegrees = 10;

    /// <summary>Fewer ink pixels than this is too little text to measure an angle from.</summary>
    private const int MinInkPoints = 400;

    /// <summary>Upper bound on the points scored per angle, to keep dense pages fast.</summary>
    private const int MaxInkPoints = 120_000;

    /// <summary>Required gain over the unturned page before an angle is trusted (photos and empty pages give no clear peak).</summary>
    private const double MinImprovement = 1.03;

    /// <summary>Measures the skew of the text on the page.</summary>
    /// <param name="image">The page, at about 100 dpi.</param>
    /// <returns>Clockwise skew of the content in degrees (rounded to 0.01°), or 0 when there is no clear answer.</returns>
    public static double Detect(GrayImage image)
    {
        var points = InkPoints(image);
        if (points.Count < MinInkPoints) return 0;

        var straight = Score(points, 0, image.Height);
        var best = 0.0;
        var bestScore = straight;

        // Coarse, then fine around the best.
        for (var a = -MaxDegrees; a <= MaxDegrees; a += 0.5)
            Consider(a);
        var coarse = best;
        for (var a = coarse - 0.5; a <= coarse + 0.5; a += 0.05)
            Consider(a);

        return bestScore >= straight * MinImprovement ? Math.Round(best, 2) : 0;

        // Keeps the angle with the highest score so far; ties keep the earlier (and for 0°, the unturned) angle.
        void Consider(double angle)
        {
            var score = Score(points, angle, image.Height);
            if (score > bestScore)
            {
                bestScore = score;
                best = angle;
            }
        }
    }

    /// <summary>
    /// Collects the positions of the ink pixels inside a 5% margin (borders and shadows would add false lines),
    /// thinned out evenly to at most about <see cref="MaxInkPoints"/>.
    /// </summary>
    private static List<(float X, float Y)> InkPoints(GrayImage image)
    {
        var area = image.Inner(0.05);
        // The same ink definition as the blank-page detector: clearly darker than the paper.
        var threshold = (int)(image.PaperLevel(area) * BlankPageDetector.InkLevel);

        var total = 0;
        for (var y = area.Top; y < area.Bottom; y++)
        for (var x = area.Left; x < area.Right; x++)
            if (image[x, y] < threshold) total++;

        // Keep the work bounded on dense pages by taking every n-th ink pixel.
        var step = Math.Max(1, total / MaxInkPoints);
        var points = new List<(float, float)>(Math.Min(total, MaxInkPoints) + 1);
        var i = 0;
        for (var y = area.Top; y < area.Bottom; y++)
        for (var x = area.Left; x < area.Right; x++)
        {
            if (image[x, y] < threshold && i++ % step == 0) points.Add((x, y));
        }
        return points;
    }

    /// <summary>Sum of squared row counts after turning the points back by <paramref name="degrees"/>.</summary>
    /// <remarks>
    /// Squaring rewards concentration: the same ink spread evenly over many rows scores lower than
    /// when it falls into a few rows, which is what straight text lines do.
    /// </remarks>
    private static double Score(List<(float X, float Y)> points, double degrees, int height)
    {
        var radians = degrees * Math.PI / 180;
        var sin = Math.Sin(radians);
        var cos = Math.Cos(radians);

        // Content turned clockwise by a: a point's row after undoing it is y·cos(a) − x·sin(a).
        // The row range is three page heights with an offset of one, so negative rows fit too;
        // points that would still fall outside are skipped.
        var offset = height;
        var rows = new int[height * 3];
        foreach (var (x, y) in points)
        {
            var row = (int)(y * cos - x * sin) + offset;
            if ((uint)row < (uint)rows.Length) rows[row]++;
        }

        double score = 0;
        foreach (var count in rows) score += (double)count * count;
        return score;
    }
}
