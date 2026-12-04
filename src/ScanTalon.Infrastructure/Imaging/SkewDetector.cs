namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Finds how far the lines of a page are turned, by the projection-profile method: when the page is
/// turned back by the right angle, ink piles up in few rows (the text lines) and the row sums vary the most.
/// </summary>
internal static class SkewDetector
{
    public const double MaxDegrees = 10;
    private const int MinInkPoints = 400;
    private const int MaxInkPoints = 120_000;

    /// <summary>Required gain over the unturned page before an angle is trusted (photos and empty pages give no clear peak).</summary>
    private const double MinImprovement = 1.03;

    /// <returns>Clockwise skew of the content in degrees, or 0 when there is no clear answer.</returns>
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

    private static List<(float X, float Y)> InkPoints(GrayImage image)
    {
        var area = image.Inner(0.05);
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
    private static double Score(List<(float X, float Y)> points, double degrees, int height)
    {
        var radians = degrees * Math.PI / 180;
        var sin = Math.Sin(radians);
        var cos = Math.Cos(radians);

        // Content turned clockwise by a: a point's row after undoing it is y·cos(a) − x·sin(a).
        var offset = height; // keeps indices positive for any angle up to 45°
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
