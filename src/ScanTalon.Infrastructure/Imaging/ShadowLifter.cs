namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Lifts the shadow along a book's spine, and any uneven light, by bringing the paper back to one
/// brightness everywhere: the paper's own level is measured in small tiles over the page, and each pixel is
/// brightened by what its surroundings lack.
/// </summary>
/// <remarks>
/// <para>
/// The paper level of a tile is its 90th percentile of brightness: on a text page most of every tile is paper,
/// so the ink does not pull it down. The levels are then described as a column factor times a row factor (see
/// <see cref="Shading"/>), as the shadow of a spine, an edge or a lid runs along the page, so a logo or a photo
/// is not taken for shadow and brightened. Tiles of printed colour (a panel, a photo) are left out of the
/// model and never brightened, as shadow on paper stays nearly grey. They are smoothed and interpolated between tile centres, so there
/// are no seams.
/// </para>
/// <para>
/// Only shadow is lifted, never light dimmed, and by at most <see cref="MaxGain"/>, so the black of a cover
/// or the table around the book is not blown up into grey noise. Every channel gets the same gain, so the
/// colour of the paper and of pictures is kept.
/// </para>
/// </remarks>
internal static class ShadowLifter
{
    /// <summary>The most a pixel is brightened: a shadow at a third of the paper's brightness is fully lifted.</summary>
    private const double MaxGain = 3;

    /// <summary>
    /// The colourfulness (largest minus smallest channel) of a tile's brightest pixels above which the tile is a
    /// printed colour, not paper. Shadow on white or yellowed paper stays nearly grey; a blue panel or a photo
    /// does not, and is never brightened.
    /// </summary>
    private const double MaxPaperChroma = 48;

    /// <summary>Brightens the shaded parts of the page in place.</summary>
    /// <param name="bgra">The pixels, 4 bytes each, row by row.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    public static void Lift(byte[] bgra, int width, int height)
    {
        var tile = Math.Max(16, Math.Min(width, height) / 40);
        var columns = (width + tile - 1) / tile;
        var rows = (height + tile - 1) / tile;
        var level = new double[rows, columns];
        var coloured = new bool[rows, columns];
        Parallel.For(0, rows, r =>
        {
            var histogram = new int[256];
            for (var c = 0; c < columns; c++)
            {
                Array.Clear(histogram);
                var count = 0;
                for (var y = r * tile; y < Math.Min(height, (r + 1) * tile); y += 2)
                for (var x = c * tile; x < Math.Min(width, (c + 1) * tile); x += 2, count++)
                    histogram[Luminance(bgra, (y * width + x) * 4)]++;
                level[r, c] = Percentile(histogram, count, 0.9);
                coloured[r, c] = Chroma(bgra, width, height, tile, r, c, level[r, c]) > MaxPaperChroma;
            }
        });
        coloured = Grow(coloured, 2);
        level = Smooth(Shading(Smooth(level, median: true), coloured), median: false);

        var all = new List<double>(rows * columns);
        foreach (var v in level) all.Add(v);
        all.Sort();
        var paper = all[(int)(all.Count * 0.9)];

        var gain = new double[rows, columns];
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < columns; c++)
            gain[r, c] = coloured[r, c] ? 1 : Math.Clamp(paper / Math.Max(1, level[r, c]), 1, MaxGain);

        Parallel.For(0, height, y =>
        {
            var gy = Math.Clamp((y + 0.5) / tile - 0.5, 0, rows - 1);
            var r0 = (int)gy;
            var r1 = Math.Min(rows - 1, r0 + 1);
            var fy = gy - r0;
            for (var x = 0; x < width; x++)
            {
                var gx = Math.Clamp((x + 0.5) / tile - 0.5, 0, columns - 1);
                var c0 = (int)gx;
                var c1 = Math.Min(columns - 1, c0 + 1);
                var fx = gx - c0;
                var g = (gain[r0, c0] * (1 - fx) + gain[r0, c1] * fx) * (1 - fy) + (gain[r1, c0] * (1 - fx) + gain[r1, c1] * fx) * fy;
                if (g <= 1.001) continue;
                var at = (y * width + x) * 4;
                for (var k = 0; k < 3; k++) bgra[at + k] = (byte)Math.Min(255, bgra[at + k] * g + 0.5);
            }
        });
    }

    /// <summary>
    /// The paper level as one factor per column times one per row, each the median across the page. A shadow
    /// along a spine or an edge darkens whole columns or rows and is kept; a logo, a photo or a dark table
    /// header darkens only some tiles of its columns and rows, so the medians pass it by and it stays dark.
    /// </summary>
    /// <param name="level">The paper level of each tile.</param>
    /// <param name="coloured">Tiles of printed colour, left out: only paper tells how the light falls.</param>
    private static double[,] Shading(double[,] level, bool[,] coloured)
    {
        var (rows, columns) = (level.GetLength(0), level.GetLength(1));
        var column = new double[columns];
        for (var c = 0; c < columns; c++)
            column[c] = Math.Max(1, Median(Enumerable.Range(0, rows).Where(r => !coloured[r, c]).Select(r => level[r, c]), 255));
        var row = new double[rows];
        for (var r = 0; r < rows; r++)
            row[r] = Median(Enumerable.Range(0, columns).Where(c => !coloured[r, c]).Select(c => level[r, c] / column[c]), 1);
        var model = new double[rows, columns];
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < columns; c++)
            model[r, c] = column[c] * row[r];
        return model;
    }

    /// <summary>The median, or <paramref name="none"/> when there are no values (a column that is all colour).</summary>
    private static double Median(IEnumerable<double> values, double none)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? none : sorted[sorted.Count / 2];
    }

    /// <summary>
    /// Marks the tiles within <paramref name="by"/> tiles of a coloured one as coloured too: inside a colour panel,
    /// a tile with white text on it has grey bright pixels and would otherwise be brightened, leaving blotches.
    /// </summary>
    private static bool[,] Grow(bool[,] coloured, int by)
    {
        var (rows, columns) = (coloured.GetLength(0), coloured.GetLength(1));
        var grown = new bool[rows, columns];
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < columns; c++)
        {
            if (!coloured[r, c]) continue;
            for (var y = Math.Max(0, r - by); y <= Math.Min(rows - 1, r + by); y++)
            for (var x = Math.Max(0, c - by); x <= Math.Min(columns - 1, c + by); x++)
                grown[y, x] = true;
        }
        return grown;
    }

    /// <summary>The mean colourfulness of a tile's pixels near its paper level: the colour of its paper.</summary>
    private static double Chroma(byte[] bgra, int width, int height, int tile, int r, int c, double level)
    {
        double sum = 0;
        var count = 0;
        for (var y = r * tile; y < Math.Min(height, (r + 1) * tile); y += 2)
        for (var x = c * tile; x < Math.Min(width, (c + 1) * tile); x += 2)
        {
            var at = (y * width + x) * 4;
            if (Luminance(bgra, at) < level - 12) continue;
            int b = bgra[at], g = bgra[at + 1], red = bgra[at + 2];
            sum += Math.Max(b, Math.Max(g, red)) - Math.Min(b, Math.Min(g, red));
            count++;
        }
        return count == 0 ? 0 : sum / count;
    }

    /// <summary>Each tile replaced by the median or the mean of itself and its neighbours.</summary>
    private static double[,] Smooth(double[,] values, bool median)
    {
        var (rows, columns) = (values.GetLength(0), values.GetLength(1));
        var result = new double[rows, columns];
        var window = new List<double>(9);
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < columns; c++)
        {
            window.Clear();
            for (var dr = -1; dr <= 1; dr++)
            for (var dc = -1; dc <= 1; dc++)
                if ((uint)(r + dr) < (uint)rows && (uint)(c + dc) < (uint)columns) window.Add(values[r + dr, c + dc]);
            if (median)
            {
                window.Sort();
                result[r, c] = window[window.Count / 2];
            }
            else result[r, c] = window.Average();
        }
        return result;
    }

    private static int Luminance(byte[] bgra, int at) => (bgra[at] * 29 + bgra[at + 1] * 150 + bgra[at + 2] * 77) >> 8;

    private static double Percentile(int[] histogram, int count, double share)
    {
        var target = count * share;
        var seen = 0;
        for (var v = 0; v < 256; v++)
        {
            seen += histogram[v];
            if (seen >= target) return v;
        }
        return 255;
    }
}
