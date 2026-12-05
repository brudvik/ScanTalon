namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Turns a BGRA image by any angle around its centre, keeping its size. Uncovered corners become white.</summary>
/// <remarks>
/// Used to straighten skewed pages by small angles. The size is kept so the page keeps its paper format;
/// the corners that rotate in from outside are filled with white so they look like paper, not black wedges.
/// Bilinear interpolation keeps text edges smooth without the cost of a higher-order filter.
/// </remarks>
internal static class ImageRotator
{
    /// <summary>Returns a rotated copy of the image.</summary>
    /// <param name="bgra">The pixels, 4 bytes each (blue, green, red, alpha), row by row.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="degrees">Clockwise, as seen on screen (y grows downwards).</param>
    /// <returns>A new pixel array of the same size.</returns>
    public static byte[] Rotate(byte[] bgra, int width, int height, double degrees)
    {
        var result = new byte[bgra.Length];
        var radians = degrees * Math.PI / 180;
        var sin = Math.Sin(radians);
        var cos = Math.Cos(radians);
        var cx = (width - 1) / 2.0;
        var cy = (height - 1) / 2.0;

        // Rows are independent, so they are computed in parallel (a 600 dpi page has ~35 million pixels).
        Parallel.For(0, height, y =>
        {
            var dy = y - cy;
            for (var x = 0; x < width; x++)
            {
                // Inverse mapping: for each target pixel, find where in the source it comes from by turning
                // it back (counter-clockwise). This leaves no holes, unlike pushing source pixels forward.
                var dx = x - cx;
                var sx = cos * dx + sin * dy + cx;
                var sy = -sin * dx + cos * dy + cy;
                Sample(bgra, width, height, sx, sy, result, (y * width + x) * 4);
            }
        });
        return result;
    }

    /// <summary>Cuts a turned rectangle out of the image and straightens it in one step.</summary>
    /// <param name="bgra">The pixels, 4 bytes each, row by row.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="area">The rectangle, in pixels of this image.</param>
    /// <returns>The straightened content of the rectangle and its size.</returns>
    /// <remarks>
    /// Each target pixel is looked up along the rectangle's own axes, so cutting and turning cost one
    /// interpolation, not two, and nothing outside the rectangle is computed.
    /// </remarks>
    public static (byte[] Pixels, int Width, int Height) Cut(byte[] bgra, int width, int height, PhotoArea area)
    {
        var w = Math.Max(1, (int)Math.Round(area.Width));
        var h = Math.Max(1, (int)Math.Round(area.Height));
        var result = new byte[w * h * 4];
        var radians = area.Degrees * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        Parallel.For(0, h, y =>
        {
            var v = y + 0.5 - h / 2.0;
            for (var x = 0; x < w; x++)
            {
                var u = x + 0.5 - w / 2.0;
                // Pixel centres are at +0.5; Sample works in pixel indices.
                var sx = area.CenterX + u * cos - v * sin - 0.5;
                var sy = area.CenterY + u * sin + v * cos - 0.5;
                Sample(bgra, width, height, sx, sy, result, (y * w + x) * 4);
            }
        });
        return (result, w, h);
    }

    /// <summary>Bilinear sample at a fractional source position, written to <paramref name="dst"/> at byte <paramref name="at"/>; outside the image counts as white paper.</summary>
    internal static void Sample(byte[] src, int width, int height, double x, double y, byte[] dst, int at)
    {
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        // Blend the four surrounding pixels, each channel separately (alpha included, which stays 255).
        for (var c = 0; c < 4; c++)
        {
            var top = Lerp(Pixel(src, width, height, x0, y0, c), Pixel(src, width, height, x0 + 1, y0, c), fx);
            var bottom = Lerp(Pixel(src, width, height, x0, y0 + 1, c), Pixel(src, width, height, x0 + 1, y0 + 1, c), fx);
            dst[at + c] = (byte)Math.Clamp(Math.Round(Lerp(top, bottom, fy)), 0, 255);
        }
    }

    /// <summary>One channel of a source pixel, or 255 (white, opaque) outside the image.</summary>
    /// <remarks>The unsigned casts check both "negative" and "too large" in one comparison.</remarks>
    private static double Pixel(byte[] src, int width, int height, int x, int y, int channel) =>
        (uint)x < (uint)width && (uint)y < (uint)height ? src[(y * width + x) * 4 + channel] : 255;

    /// <summary>Linear interpolation from <paramref name="a"/> (t = 0) to <paramref name="b"/> (t = 1).</summary>
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
