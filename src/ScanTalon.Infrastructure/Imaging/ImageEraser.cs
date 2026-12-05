using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Wipes parts of a BGRA image clean in the colour of the paper around them.</summary>
/// <remarks>
/// The colour is the average of a thin ring just outside the part, not plain white, so a wiped finger
/// or stamp on grey or yellowed paper does not leave a white patch behind.
/// </remarks>
internal static class ImageEraser
{
    /// <summary>Width of the ring the paper colour is taken from, in pixels.</summary>
    private const int Ring = 4;

    /// <summary>Fills <paramref name="area"/> with the colour around it.</summary>
    /// <param name="bgra">The pixels, changed in place.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="area">The part to wipe, in fractions of the image.</param>
    public static void Erase(byte[] bgra, int width, int height, PageArea area)
    {
        var x0 = Math.Clamp((int)Math.Floor(area.Left * width), 0, width);
        var y0 = Math.Clamp((int)Math.Floor(area.Top * height), 0, height);
        var x1 = Math.Clamp((int)Math.Ceiling((area.Left + area.Width) * width), x0, width);
        var y1 = Math.Clamp((int)Math.Ceiling((area.Top + area.Height) * height), y0, height);
        if (x1 == x0 || y1 == y0) return;

        var colour = Average(bgra, width, height, (x, y) =>
            x >= x0 - Ring && x < x1 + Ring && y >= y0 - Ring && y < y1 + Ring && !(x >= x0 && x < x1 && y >= y0 && y < y1),
            x0 - Ring, y0 - Ring, x1 + Ring, y1 + Ring);
        Fill(bgra, width, (x, y) => true, x0, y0, x1, y1, colour);
    }

    /// <summary>
    /// The average colour of the pixels inside the bounds for which <paramref name="include"/> is true;
    /// white when there are none (the whole image is being wiped).
    /// </summary>
    internal static (byte B, byte G, byte R) Average(
        byte[] bgra, int width, int height, Func<int, int, bool> include, int left, int top, int right, int bottom)
    {
        long b = 0, g = 0, r = 0, n = 0;
        for (var y = Math.Max(0, top); y < Math.Min(height, bottom); y++)
        for (var x = Math.Max(0, left); x < Math.Min(width, right); x++)
        {
            if (!include(x, y)) continue;
            var at = (y * width + x) * 4;
            b += bgra[at];
            g += bgra[at + 1];
            r += bgra[at + 2];
            n++;
        }
        return n == 0 ? ((byte)255, (byte)255, (byte)255) : ((byte)(b / n), (byte)(g / n), (byte)(r / n));
    }

    /// <summary>Sets the pixels inside the bounds for which <paramref name="include"/> is true to <paramref name="colour"/>.</summary>
    internal static void Fill(byte[] bgra, int width, Func<int, int, bool> include, int left, int top, int right, int bottom, (byte B, byte G, byte R) colour)
    {
        var height = bgra.Length / 4 / width;
        for (var y = Math.Max(0, top); y < Math.Min(height, bottom); y++)
        for (var x = Math.Max(0, left); x < Math.Min(width, right); x++)
        {
            if (!include(x, y)) continue;
            var at = (y * width + x) * 4;
            bgra[at] = colour.B;
            bgra[at + 1] = colour.G;
            bgra[at + 2] = colour.R;
            bgra[at + 3] = 255;
        }
    }
}
