namespace ScanTalon.Infrastructure.Imaging;

/// <summary>A turned rectangle: where a photo lies on the glass.</summary>
/// <param name="CenterX">Centre, in pixels from the left.</param>
/// <param name="CenterY">Centre, in pixels from the top.</param>
/// <param name="Width">Size along the rectangle's own horizontal side.</param>
/// <param name="Height">Size along its vertical side.</param>
/// <param name="Degrees">How far it is turned clockwise; between -45 and 45, so a photo is never stood on its side.</param>
internal readonly record struct PhotoArea(double CenterX, double CenterY, double Width, double Height, double Degrees)
{
    /// <summary>The same area in an image <paramref name="factor"/> times as large.</summary>
    public PhotoArea Scaled(double factor) => new(CenterX * factor, CenterY * factor, Width * factor, Height * factor, Degrees);
}

/// <summary>
/// Finds the photos (or receipts, cards, …) laid on the glass of a flatbed scan, each as a turned
/// rectangle, so they can be cut out and straightened.
/// </summary>
/// <remarks>
/// <para>
/// The lid is white, so everything clearly darker than the paper colour at the edges belongs to an
/// item. The marked pixels are grown by a few pixels to close small gaps (light areas in a photo), and
/// each connected group large enough to be a photo is kept. Its smallest enclosing rectangle is found
/// with rotating calipers on the convex hull: one side of the best rectangle always lies along a hull
/// edge, so only those directions need trying.
/// </para>
/// <para>
/// Works on a small grayscale copy (see <see cref="WindowsImageCodec.LoadGrayAsync"/>); the caller scales
/// the areas up to the full image. Photos with a white border on a white lid cannot be told apart from
/// it; their border is cut off.
/// </para>
/// </remarks>
internal static class PhotoFinder
{
    /// <summary>How much darker than the lid a pixel must be to belong to an item.</summary>
    private const int Contrast = 18;

    /// <summary>Pixels the marked areas are grown by, to bridge light parts inside a photo.</summary>
    private const int Grow = 2;

    /// <summary>The smallest item kept, as a share of the image area: smaller marks are dust or hair.</summary>
    private const double MinArea = 0.01;

    /// <summary>
    /// The share of an item's outline that must be clearly darker than the lid. A photo is ink nearly
    /// everywhere; a logo or a block of text on a white letter is mostly paper, and is not a photo.
    /// </summary>
    private const double MinFill = 0.5;

    /// <summary>
    /// The most ink allowed outside the items, as a share of the image area. Around photos there is only
    /// the lid (and some dust); text around a logo means the page is a document, which stays whole.
    /// </summary>
    private const double MaxLooseInk = 0.005;

    /// <summary>The photos, top to bottom and then left to right; empty when there are none, or one item fills the glass.</summary>
    public static IReadOnlyList<PhotoArea> Find(GrayImage image)
    {
        var marked = Marked(image);
        var mask = Grown(marked, image.Width, image.Height);
        var areas = new List<PhotoArea>();
        var inkInItems = 0;
        foreach (var (hull, inked) in Groups(mask, marked, image.Width, image.Height, (int)(MinArea * image.Width * image.Height)))
        {
            if (inked < MinFill * Geometry.Area(hull)) return []; // part of a document, so the page is not a set of photos
            inkInItems += inked;
            var area = SmallestRectangle(hull);
            area = area with { Width = Math.Max(1, area.Width - 2 * Grow), Height = Math.Max(1, area.Height - 2 * Grow) };
            if (area.Width < image.Width * 0.05 || area.Height < image.Height * 0.05) continue; // a line, not a photo
            areas.Add(area);
        }

        var ink = marked.Count(m => m);
        if (ink - inkInItems > MaxLooseInk * image.Width * image.Height) return [];

        // A single item covering nearly the whole glass is a full-page document: nothing to cut out.
        if (areas.Count == 1 && areas[0].Width * areas[0].Height > 0.9 * image.Width * image.Height) return [];

        // Reading order: items whose centres are within a fifth of the height count as one row.
        var band = image.Height / 5.0;
        return areas.OrderBy(a => Math.Floor(a.CenterY / band)).ThenBy(a => a.CenterX).ToList();
    }

    /// <summary>Marks pixels clearly darker than the lid; a thin frame at the image edge is ignored (shadows of the glass edge).</summary>
    private static bool[] Marked(GrayImage image)
    {
        int w = image.Width, h = image.Height;
        var edge = new List<byte>();
        for (var x = 0; x < w; x += 2) { edge.Add(image[x, 0]); edge.Add(image[x, h - 1]); }
        for (var y = 0; y < h; y += 2) { edge.Add(image[0, y]); edge.Add(image[w - 1, y]); }
        edge.Sort();
        var threshold = edge[edge.Count / 2] - Contrast;

        var margin = Math.Max(2, Math.Min(w, h) / 100);
        var mask = new bool[w * h];
        for (var y = margin; y < h - margin; y++)
        for (var x = margin; x < w - margin; x++)
            mask[y * w + x] = image[x, y] < threshold;
        return mask;
    }

    /// <summary>The mask grown by <see cref="Grow"/> pixels in every direction (a square dilation, done row then column).</summary>
    private static bool[] Grown(bool[] mask, int w, int h)
    {
        var rows = new bool[mask.Length];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            if (mask[y * w + x])
                for (var dx = Math.Max(0, x - Grow); dx <= Math.Min(w - 1, x + Grow); dx++) rows[y * w + dx] = true;
        var result = new bool[mask.Length];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            if (rows[y * w + x])
                for (var dy = Math.Max(0, y - Grow); dy <= Math.Min(h - 1, y + Grow); dy++) result[dy * w + x] = true;
        return result;
    }

    /// <summary>
    /// The convex hull of every connected group of at least <paramref name="minPixels"/> pixels in
    /// <paramref name="mask"/>, with how many of its pixels were marked before growing.
    /// </summary>
    private static IEnumerable<(IReadOnlyList<(double X, double Y)> Hull, int Inked)> Groups(bool[] mask, bool[] marked, int w, int h, int minPixels)
    {
        var seen = new bool[mask.Length];
        var queue = new Queue<int>();
        for (var start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start]) continue;
            // Each row's leftmost and rightmost pixel are enough for the hull.
            var left = new Dictionary<int, int>();
            var right = new Dictionary<int, int>();
            var count = 0;
            var inked = 0;
            seen[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var i = queue.Dequeue();
                int x = i % w, y = i / w;
                count++;
                if (marked[i]) inked++;
                left[y] = left.TryGetValue(y, out var l) ? Math.Min(l, x) : x;
                right[y] = right.TryGetValue(y, out var r) ? Math.Max(r, x) : x;
                if (x > 0) Visit(i - 1);
                if (x < w - 1) Visit(i + 1);
                if (y > 0) Visit(i - w);
                if (y < h - 1) Visit(i + w);
            }
            if (count < minPixels) continue;

            // Pixel corners, so a one-pixel-wide row still has a width.
            var points = left.SelectMany(kv => new[] { ((double)kv.Value, (double)kv.Key), (kv.Value, kv.Key + 1.0) })
                .Concat(right.SelectMany(kv => new[] { (kv.Value + 1.0, (double)kv.Key), (kv.Value + 1.0, kv.Key + 1.0) }));
            yield return (Geometry.ConvexHull(points.ToList()), inked);
        }

        void Visit(int i)
        {
            if (!mask[i] || seen[i]) return;
            seen[i] = true;
            queue.Enqueue(i);
        }
    }

    /// <summary>The smallest-area rectangle around the hull (rotating calipers), turned by at most 45°.</summary>
    private static PhotoArea SmallestRectangle(IReadOnlyList<(double X, double Y)> hull)
    {
        var best = new PhotoArea(0, 0, double.MaxValue, double.MaxValue, 0);
        for (var i = 0; i < hull.Count; i++)
        {
            var (ax, ay) = hull[i];
            var (bx, by) = hull[(i + 1) % hull.Count];
            var angle = Math.Atan2(by - ay, bx - ax);
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            foreach (var (x, y) in hull)
            {
                var u = x * cos + y * sin;
                var v = -x * sin + y * cos;
                minU = Math.Min(minU, u); maxU = Math.Max(maxU, u);
                minV = Math.Min(minV, v); maxV = Math.Max(maxV, v);
            }
            if ((maxU - minU) * (maxV - minV) >= best.Width * best.Height) continue;
            double cu = (minU + maxU) / 2, cv = (minV + maxV) / 2;
            best = new PhotoArea(cu * cos - cv * sin, cu * sin + cv * cos, maxU - minU, maxV - minV, angle * 180 / Math.PI);
        }

        // Bring the angle into (-45, 45]: turning by 90° swaps the sides.
        var degrees = best.Degrees;
        var (width, height) = (best.Width, best.Height);
        while (degrees > 45) { degrees -= 90; (width, height) = (height, width); }
        while (degrees <= -45) { degrees += 90; (width, height) = (height, width); }
        return best with { Width = width, Height = height, Degrees = degrees };
    }
}
