namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Plane geometry for the image analysis.</summary>
internal static class Geometry
{
    /// <summary>The convex hull of the points, counter-clockwise, without repeated or collinear points.</summary>
    /// <param name="points">Any number of points; duplicates are fine.</param>
    /// <returns>The hull's corners (fewer than three when all points lie on a line).</returns>
    /// <remarks>Andrew's monotone chain: sort, then build the lower and upper halves; O(n log n).</remarks>
    public static IReadOnlyList<(double X, double Y)> ConvexHull(IReadOnlyList<(double X, double Y)> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3) return sorted;

        var hull = new List<(double X, double Y)>(sorted.Count * 2);
        foreach (var p in sorted) Add(p, 2);
        var lowerSize = hull.Count + 1;
        for (var i = sorted.Count - 2; i >= 0; i--) Add(sorted[i], lowerSize);
        hull.RemoveAt(hull.Count - 1); // the first point closes the loop
        return hull;

        void Add((double X, double Y) p, int keep)
        {
            while (hull.Count >= keep && Cross(hull[^2], hull[^1], p) <= 0) hull.RemoveAt(hull.Count - 1);
            hull.Add(p);
        }
    }

    /// <summary>Positive when o → a → b turns left (counter-clockwise in a y-up system).</summary>
    private static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) =>
        (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
}
