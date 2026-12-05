namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Pulls a curved page flat: every column of the image is shifted up or down, by different amounts at
/// different heights, so that each text line comes out straight.
/// </summary>
/// <remarks>
/// <para>
/// A book on the glass bulges towards the spine, and its lines bend away from the glass there. For each
/// column, the curves give how far each line lies from where it belongs (its height in the middle of the
/// line); between lines the shift is interpolated, above the first and below the last it is kept. A line
/// that does not reach a column (the other column of a two-column page, a short last line) does not decide
/// that column, unless no line reaches it.
/// </para>
/// <para>
/// The shift is computed on a coarse grid of columns and interpolated in between, and a one-off bad line is
/// smoothed away with the median of each line and its neighbours. Only vertical shifts are made: the
/// narrowing of the text close to the spine stays, but the lines read straight and text recognition reads
/// them much better.
/// </para>
/// </remarks>
internal static class PageFlattener
{
    /// <summary>Columns of the shift grid are this many pixels apart.</summary>
    private const int Step = 8;

    /// <summary>Returns a flattened copy of the image.</summary>
    /// <param name="bgra">The pixels, 4 bytes each, row by row, with the text upright.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="curves">The text lines, top to bottom (see <see cref="TextCurves.Find"/>).</param>
    public static byte[] Flatten(byte[] bgra, int width, int height, IReadOnlyList<TextCurve> curves)
    {
        var columns = width / Step + 2;
        var shift = new float[columns * height];
        Parallel.For(0, columns, c => FillColumn(shift, c, height, width, curves));

        var result = new byte[bgra.Length];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var c = x / Step;
                var t = (x - c * Step) / (double)Step;
                var d = shift[c * height + y] * (1 - t) + shift[(c + 1) * height + y] * t;
                ImageRotator.Sample(bgra, width, height, x, y + d, result, (y * width + x) * 4);
            }
        });
        return result;
    }

    /// <summary>The shift of every row in grid column <paramref name="c"/>: how far down in the source each output row is found.</summary>
    private static void FillColumn(float[] shift, int c, int height, int width, IReadOnlyList<TextCurve> curves)
    {
        var x = Math.Min(c * Step, width - 1);
        var margin = 0.05 * width;
        var reaching = curves.Where(k => x >= k.MinX - margin && x <= k.MaxX + margin).ToList();
        var used = reaching.Count > 0 ? reaching : curves;
        if (used.Count == 0) return;

        var targets = used.Select(k => k.Target).ToArray();
        var raw = used.Select(k => k.At(x) - k.Target).ToArray();
        var offsets = new double[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            // Median of the line and its neighbours: one badly fitted line does not tear the page.
            var window = raw.Skip(Math.Max(0, i - 1)).Take(i == 0 ? 2 : 3).Order().ToArray();
            offsets[i] = raw.Length < 3 ? raw[i] : window[window.Length / 2];
        }

        var line = 0;
        for (var y = 0; y < height; y++)
        {
            while (line < targets.Length - 1 && targets[line + 1] <= y) line++;
            double d;
            if (y <= targets[0]) d = offsets[0];
            else if (line >= targets.Length - 1) d = offsets[^1];
            else
            {
                var t = (y - targets[line]) / Math.Max(1e-6, targets[line + 1] - targets[line]);
                d = offsets[line] + (offsets[line + 1] - offsets[line]) * t;
            }
            shift[c * height + y] = (float)d;
        }
    }

    /// <summary>Turns BGRA pixels clockwise by a quarter-turn multiple; lossless.</summary>
    /// <returns>The turned pixels and their size.</returns>
    public static (byte[] Pixels, int Width, int Height) QuarterTurn(byte[] bgra, int width, int height, int degrees)
    {
        degrees = ((degrees % 360) + 360) % 360;
        if (degrees == 0) return (bgra, width, height);
        var (w, h) = degrees == 180 ? (width, height) : (height, width);
        var result = new byte[bgra.Length];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var (tx, ty) = degrees switch
                {
                    90 => (height - 1 - y, x),
                    180 => (width - 1 - x, height - 1 - y),
                    _ => (y, width - 1 - x),
                };
                Buffer.BlockCopy(bgra, (y * width + x) * 4, result, (ty * w + tx) * 4, 4);
            }
        });
        return (result, w, h);
    }
}
