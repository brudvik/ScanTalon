namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Finds the holes of a hole punch along the edges of a scanned page and fills them in the paper's colour.</summary>
/// <remarks>
/// <para>
/// Filing holes are round, 5–8 mm across and sit about 12 mm from an edge (ISO 838 puts them 12 mm in;
/// two- and four-hole punches differ only in the spacing). In a scan they show what was behind the paper:
/// the dark background of a document feeder, or the shadowed edge of the lid. So a hole is a dark,
/// round, filled blob of that size, within 25 mm of an edge.
/// </para>
/// <para>
/// The search runs on a copy reduced to about 100 dpi, which keeps it fast on 600 dpi scans and is
/// plenty to measure a 6 mm circle. A blob counts as a hole when it is 4–10 mm across, about as wide as
/// high, and fills 60–95 % of its bounding box (a circle fills 79 %): text such as an "o" is a ring,
/// a bullet is too small, and a square logo fills its box completely. Blobs touching the edge of the
/// scan are left alone, as they are more likely the edge of the paper than a hole.
/// </para>
/// </remarks>
internal static class PunchHoles
{
    private const double BandMm = 25, MinMm = 4, MaxMm = 10;

    /// <summary>Fills every punched hole found; returns how many.</summary>
    /// <param name="bgra">The pixels at full resolution, changed in place.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="dpi">The scan resolution, which says how many pixels a millimetre is.</param>
    /// <returns>The number of holes filled.</returns>
    public static int Remove(byte[] bgra, int width, int height, int dpi)
    {
        var f = Math.Max(1, (int)Math.Round(dpi / 100.0));
        int sw = width / f, sh = height / f;
        if (sw < 10 || sh < 10) return 0;
        var lum = Reduce(bgra, width, f, sw, sh);
        var pxPerMm = dpi / (double)f / 25.4;
        var band = (int)(BandMm * pxPerMm);
        bool InBand(int x, int y) => x < band || x >= sw - band || y < band || y >= sh - band;

        var paper = MedianInBand(lum, sw, sh, InBand);
        var dark = paper - 50;
        if (dark <= 0) return 0;

        var seen = new bool[sw * sh];
        var maxCount = (int)Math.Pow(MaxMm * pxPerMm, 2);
        var holes = 0;
        var stack = new Stack<int>();
        for (var y = 0; y < sh; y++)
        for (var x = 0; x < sw; x++)
        {
            var start = y * sw + x;
            if (seen[start] || lum[start] >= dark || !InBand(x, y)) continue;

            // Flood the dark blob, giving up on blobs larger than any hole (a dark border, a photo).
            int minX = x, maxX = x, minY = y, maxY = y, count = 0;
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                var at = stack.Pop();
                int px = at % sw, py = at / sw;
                count++;
                minX = Math.Min(minX, px); maxX = Math.Max(maxX, px);
                minY = Math.Min(minY, py); maxY = Math.Max(maxY, py);
                if (px > 0) Visit(at - 1);
                if (px < sw - 1) Visit(at + 1);
                if (py > 0) Visit(at - sw);
                if (py < sh - 1) Visit(at + sw);
            }

            int bw = maxX - minX + 1, bh = maxY - minY + 1;
            var round = bw / pxPerMm is >= MinMm and <= MaxMm && bh / pxPerMm is >= MinMm and <= MaxMm
                && bw <= bh * 1.33 && bh <= bw * 1.33
                && count / (double)(bw * bh) is >= 0.6 and <= 0.95;
            var touchesEdge = minX == 0 || minY == 0 || maxX == sw - 1 || maxY == sh - 1;
            if (count > maxCount || !round || touchesEdge) continue;

            Fill(bgra, width, height, (minX + maxX + 1) / 2.0 * f, (minY + maxY + 1) / 2.0 * f, Math.Max(bw, bh) / 2.0 * f);
            holes++;
        }
        return holes;

        void Visit(int at)
        {
            if (seen[at] || lum[at] >= dark) return;
            seen[at] = true;
            stack.Push(at);
        }
    }

    /// <summary>Fills a circle a little larger than the hole (to take its shadow too) with the colour of the paper around it.</summary>
    private static void Fill(byte[] bgra, int width, int height, double cx, double cy, double radius)
    {
        var inner = radius * 1.3 + 2;
        var outer = inner * 1.4;
        bool Within(int x, int y, double r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;
        int left = (int)(cx - outer), top = (int)(cy - outer), right = (int)(cx + outer) + 1, bottom = (int)(cy + outer) + 1;

        var colour = ImageEraser.Average(bgra, width, height, (x, y) => Within(x, y, outer) && !Within(x, y, inner), left, top, right, bottom);
        ImageEraser.Fill(bgra, width, (x, y) => Within(x, y, inner), left, top, right, bottom, colour);
    }

    /// <summary>Brightness at 1/<paramref name="f"/> of the size, each pixel the average of an f × f block.</summary>
    private static byte[] Reduce(byte[] bgra, int width, int f, int sw, int sh)
    {
        var lum = new byte[sw * sh];
        Parallel.For(0, sh, sy =>
        {
            for (var sx = 0; sx < sw; sx++)
            {
                var sum = 0;
                for (var dy = 0; dy < f; dy++)
                for (var dx = 0; dx < f; dx++)
                {
                    var at = ((sy * f + dy) * width + sx * f + dx) * 4;
                    sum += (bgra[at] * 29 + bgra[at + 1] * 150 + bgra[at + 2] * 77) >> 8;
                }
                lum[sy * sw + sx] = (byte)(sum / (f * f));
            }
        });
        return lum;
    }

    /// <summary>The median brightness near the edges: the paper, as it covers most of the margins.</summary>
    private static int MedianInBand(byte[] lum, int sw, int sh, Func<int, int, bool> inBand)
    {
        var histogram = new int[256];
        var n = 0;
        for (var y = 0; y < sh; y++)
        for (var x = 0; x < sw; x++)
        {
            if (!inBand(x, y)) continue;
            histogram[lum[y * sw + x]]++;
            n++;
        }
        var seen = 0;
        for (var v = 0; v < 256; v++)
        {
            seen += histogram[v];
            if (seen * 2 >= n) return v;
        }
        return 255;
    }
}
