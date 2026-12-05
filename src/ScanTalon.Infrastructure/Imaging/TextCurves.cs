using ScanTalon.Application.Abstractions;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>One text line on a curved page: where its words lie, as a smooth curve across the page.</summary>
/// <param name="MinX">Left end of the line, in pixels.</param>
/// <param name="MaxX">Right end of the line, in pixels.</param>
/// <param name="Coefficients">The polynomial y(x) through the words' centres, lowest power first, in x divided by <paramref name="Scale"/>.</param>
/// <param name="Scale">The page width, which x is divided by, so the powers stay in a sensible range.</param>
/// <param name="Height">The typical height of the line's words.</param>
internal sealed record TextCurve(double MinX, double MaxX, double[] Coefficients, double Scale, double Height)
{
    /// <summary>The line's height on the page at <paramref name="x"/>; beyond its ends, the value at the nearest end.</summary>
    public double At(double x)
    {
        var u = Math.Clamp(x, MinX, MaxX) / Scale;
        var y = 0.0;
        for (var i = Coefficients.Length - 1; i >= 0; i--) y = y * u + Coefficients[i];
        return y;
    }

    /// <summary>Where the line goes on the flattened page: its height in the middle.</summary>
    public double Target => At((MinX + MaxX) / 2);

    /// <summary>How far the line bows away from the straight line between its ends: the bend, without any skew.</summary>
    public double Bow()
    {
        var (left, right) = (At(MinX), At(MaxX));
        var most = 0.0;
        for (var i = 1; i < 20; i++)
        {
            var x = MinX + (MaxX - MinX) * i / 20;
            most = Math.Max(most, Math.Abs(At(x) - (left + (right - left) * i / 20)));
        }
        return most;
    }
}

/// <summary>
/// Finds the text lines of a page as curves, from the words text recognition found: on a book page that
/// bulges towards the spine, the lines bend, and their curves tell how the page must be pulled flat.
/// </summary>
/// <remarks>
/// Words are chained into lines from left to right, each word joining the line whose last word is close
/// to its left at about the same height, so a line is followed along its bend; grouping by height alone
/// would break a bent line into pieces. A polynomial is fitted through each line's word centres, once more
/// after leaving out words that lie far off it (a misread word, a footnote mark).
/// </remarks>
internal static class TextCurves
{
    /// <summary>A line needs this many words to show its shape.</summary>
    private const int MinWords = 4;

    /// <summary>A line must span at least this share of the text's width to count.</summary>
    private const double MinSpan = 0.3;

    /// <summary>The curves of the page's longer lines, top to bottom.</summary>
    /// <param name="words">The recognised words.</param>
    /// <param name="scale">Multiplies the word coordinates into pixels of the image being flattened.</param>
    /// <param name="width">The width of that image.</param>
    public static List<TextCurve> Find(IReadOnlyList<RecognizedWord> words, double scale, int width)
    {
        var boxes = words.Where(w => !string.IsNullOrWhiteSpace(w.Text) && w.Width > 0 && w.Height > 0)
            .Select(w => (X: w.X * scale, Right: (w.X + w.Width) * scale, Middle: (w.Y + w.Height / 2) * scale, Height: w.Height * scale))
            .OrderBy(w => w.X).ToList();
        if (boxes.Count == 0) return [];

        var lines = new List<List<(double X, double Right, double Middle, double Height)>>();
        foreach (var word in boxes)
        {
            var best = -1;
            var bestDistance = double.MaxValue;
            for (var i = 0; i < lines.Count; i++)
            {
                var last = lines[i][^1];
                var size = Math.Max(word.Height, last.Height);
                var gap = word.X - last.Right;
                var distance = Math.Abs(word.Middle - last.Middle);
                if (gap < -0.5 * size || gap > 3 * size || distance > 0.45 * size || Math.Abs(word.Height - last.Height) > 0.5 * size) continue;
                if (distance < bestDistance) (best, bestDistance) = (i, distance);
            }
            if (best < 0) lines.Add([word]);
            else lines[best].Add(word);
        }

        var textWidth = boxes.Max(b => b.Right) - boxes.Min(b => b.X);
        var curves = new List<TextCurve>();
        foreach (var line in lines.Where(l => l.Count >= MinWords && l[^1].Right - l[0].X >= MinSpan * textWidth))
        {
            var height = line.Select(w => w.Height).Order().ElementAt(line.Count / 2);
            var points = line.Select(w => ((w.X + w.Right) / 2, w.Middle)).ToList();
            var degree = points.Count >= 6 ? 3 : 2;
            var fit = Fit(points, degree, width);
            // Once more without the words far off the first fit.
            var kept = points.Where(p => Math.Abs(Evaluate(fit, p.Item1 / width) - p.Item2) <= 0.35 * height).ToList();
            if (kept.Count >= MinWords && kept.Count < points.Count) fit = Fit(kept, kept.Count >= 6 ? 3 : 2, width);
            curves.Add(new TextCurve(line[0].X, line[^1].Right, fit, width, height));
        }
        return curves.OrderBy(c => c.Target).ToList();
    }

    /// <summary>
    /// How bent the lines are, as a share of their letter height: 0 for a flat page. The upper quartile, not the
    /// median: towards the spine the lines far from the middle of the page bend most, and those close to it
    /// hardly, so half the lines may look straight on a page that clearly needs flattening.
    /// </summary>
    public static double Bend(IReadOnlyList<TextCurve> curves) =>
        curves.Count == 0 ? 0 : curves.Select(c => c.Bow() / c.Height).Order().ElementAt(curves.Count * 3 / 4);

    /// <summary>Least-squares polynomial of <paramref name="degree"/> through the points, x divided by <paramref name="scale"/>.</summary>
    internal static double[] Fit(IReadOnlyList<(double X, double Y)> points, int degree, double scale)
    {
        var n = degree + 1;
        var a = new double[n, n + 1];
        foreach (var (x, y) in points)
        {
            var u = x / scale;
            for (var row = 0; row < n; row++)
            {
                for (var col = 0; col < n; col++) a[row, col] += Math.Pow(u, row + col);
                a[row, n] += y * Math.Pow(u, row);
            }
        }
        // Gaussian elimination with partial pivoting on the normal equations (at most 4 unknowns).
        for (var col = 0; col < n; col++)
        {
            var pivot = col;
            for (var row = col + 1; row < n; row++) if (Math.Abs(a[row, col]) > Math.Abs(a[pivot, col])) pivot = row;
            for (var k = 0; k <= n; k++) (a[col, k], a[pivot, k]) = (a[pivot, k], a[col, k]);
            if (Math.Abs(a[col, col]) < 1e-12) return [points.Average(p => p.Y)]; // degenerate: all words in one spot
            for (var row = 0; row < n; row++)
            {
                if (row == col) continue;
                var factor = a[row, col] / a[col, col];
                for (var k = col; k <= n; k++) a[row, k] -= factor * a[col, k];
            }
        }
        var result = new double[n];
        for (var i = 0; i < n; i++) result[i] = a[i, n] / a[i, i];
        return result;
    }

    private static double Evaluate(double[] coefficients, double u)
    {
        var y = 0.0;
        for (var i = coefficients.Length - 1; i >= 0; i--) y = y * u + coefficients[i];
        return y;
    }
}
