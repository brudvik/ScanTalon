using ScanTalon.Application.Abstractions;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Widens the text that is squeezed towards a book's spine, where the page turns away from the glass: the
/// letters there look narrower than in the middle of the page, and each column is stretched by how much.
/// </summary>
/// <remarks>
/// <para>
/// How squeezed the text is comes from the recognised words: the width of a word divided by its number of
/// letters, collected in bands across the page. The median of the bands on the half away from the spine is the
/// true letter width, and a band whose letters are narrower is stretched by the ratio. Single bands are smoothed with their neighbours, and
/// a band with too few words takes its value from the bands beside it. Only the half of the text towards the
/// spine is stretched, and only when the bands at its edge are squeezed, as a spine squeezes most at the edge.
/// </para>
/// <para>
/// The page keeps its size: the stretched text pushes into the margin on the spine's side, which is
/// squeezed instead. When that margin is too narrow, the whole page is scaled to fit. Only columns move,
/// never rows, so the straight lines from flattening stay straight.
/// </para>
/// </remarks>
internal static class PageStretcher
{
    /// <summary>Bands across the text.</summary>
    private const int Bands = 24;

    /// <summary>A band needs this many words for its letter width to count.</summary>
    private const int MinWordsPerBand = 4;

    /// <summary>Squeezing below this is left alone: letter widths vary by this much anyway.</summary>
    private const double MinStretch = 1.08;

    /// <summary>The most a column is widened.</summary>
    private const double MaxStretch = 2;

    /// <summary>How much each column of the image should be widened, or null when the text is nowhere squeezed.</summary>
    /// <param name="words">The recognised words, in pixels of the image.</param>
    /// <param name="width">The image's width.</param>
    public static double[]? Profile(IReadOnlyList<RecognizedWord> words, int width)
    {
        var usable = words.Where(w => w.Text.Count(char.IsLetter) >= 3 && w.Width > 0).ToList();
        if (usable.Count < Bands) return null;
        var left = usable.Min(w => w.X);
        var right = usable.Max(w => w.X + w.Width);
        var bandWidth = (right - left) / Bands;
        if (bandWidth <= 0) return null;

        var letter = new double[Bands];
        for (var b = 0; b < Bands; b++)
        {
            var widths = usable.Where(w => (int)Math.Min(Bands - 1, (w.X + w.Width / 2 - left) / bandWidth) == b)
                .Select(w => w.Width / w.Text.Length).Order().ToList();
            letter[b] = widths.Count >= MinWordsPerBand ? widths[widths.Count / 2] : double.NaN;
        }
        if (letter.Count(v => !double.IsNaN(v)) < Bands / 2) return null;

        // The spine is on the side where the letters are narrower. The true letter width is measured on the
        // other half only: the squeezed part can reach far into the page, and would pull a median of all down.
        var leftHalf = Median(letter.Take(Bands / 2));
        var rightHalf = Median(letter.Skip(Bands / 2));
        if (double.IsNaN(leftHalf) || double.IsNaN(rightHalf)) return null;
        var spineRight = rightHalf <= leftHalf;
        var truth = spineRight ? leftHalf : rightHalf;

        var factor = letter.Select(v => double.IsNaN(v) ? double.NaN : Math.Clamp(truth / v, 1, MaxStretch)).ToArray();
        Fill(factor);
        factor = factor.Select((_, i) => factor.Skip(Math.Max(0, i - 1)).Take(i == 0 ? 2 : 3).Average()).ToArray();

        // A spine squeezes the text more and more towards one edge. Only the half towards that edge is
        // stretched, and only when the outermost bands are squeezed: narrow letters elsewhere (italics, a
        // narrow typeface in one column) are not the spine's doing.
        var outer = spineRight ? factor.Skip(Bands - 2).Average() : factor.Take(2).Average();
        if (outer < MinStretch) return null;
        for (var b = 0; b < Bands / 2; b++) factor[spineRight ? b : Bands - 1 - b] = 1;

        var profile = new double[width];
        for (var x = 0; x < width; x++)
        {
            if (x < left || x >= right) { profile[x] = 1; continue; }
            var f = factor[(int)Math.Min(Bands - 1, (x - left) / bandWidth)];
            profile[x] = f < MinStretch ? 1 : f;
        }

        // The margin on the spine's side takes up what the text gains.
        var (from, to) = spineRight ? ((int)right, width) : (0, (int)left);
        var gained = profile.Sum() - width;
        var margin = Math.Max(0, to - from);
        var squeeze = margin > 0 ? Math.Max(0.25, 1 - gained / margin) : 1;
        for (var x = from; x < to; x++) profile[x] = squeeze;
        return profile;
    }

    /// <summary>Returns the image with each column widened by <paramref name="profile"/>, scaled back to the same width.</summary>
    /// <param name="bgra">The pixels, 4 bytes each, row by row.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="profile">The widening of each column (see <see cref="Profile"/>).</param>
    public static byte[] Stretch(byte[] bgra, int width, int height, double[] profile)
    {
        // Where each source column ends up: the running sum of the widenings, scaled so the page keeps its width.
        var position = new double[width + 1];
        for (var x = 0; x < width; x++) position[x + 1] = position[x] + profile[x];
        var scale = width / position[width];

        // For each output column, the source column it comes from: walk both together, as both only increase.
        var source = new double[width];
        var s = 0;
        for (var x = 0; x < width; x++)
        {
            var target = (x + 0.5) / scale;
            while (s < width - 1 && position[s + 1] < target) s++;
            var span = position[s + 1] - position[s];
            source[x] = s + (span > 0 ? (target - position[s]) / span : 0) - 0.5;
        }

        var result = new byte[bgra.Length];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++) ImageRotator.Sample(bgra, width, height, source[x], y, result, (y * width + x) * 4);
        });
        return result;
    }

    /// <summary>The median of the values that are known, or NaN when none is.</summary>
    private static double Median(IEnumerable<double> values)
    {
        var known = values.Where(v => !double.IsNaN(v)).Order().ToList();
        return known.Count == 0 ? double.NaN : known[known.Count / 2];
    }

    /// <summary>Gives bands without a value the value of the nearest band that has one.</summary>
    private static void Fill(double[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (!double.IsNaN(values[i])) continue;
            for (var d = 1; d < values.Length; d++)
            {
                if (i - d >= 0 && !double.IsNaN(values[i - d])) { values[i] = values[i - d]; break; }
                if (i + d < values.Length && !double.IsNaN(values[i + d])) { values[i] = values[i + d]; break; }
            }
        }
    }
}
