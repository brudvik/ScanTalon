namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Turns a BGRA image by any angle around its centre, keeping its size. Uncovered corners become white.</summary>
internal static class ImageRotator
{
    /// <param name="degrees">Clockwise, as seen on screen (y grows downwards).</param>
    public static byte[] Rotate(byte[] bgra, int width, int height, double degrees)
    {
        var result = new byte[bgra.Length];
        var radians = degrees * Math.PI / 180;
        var sin = Math.Sin(radians);
        var cos = Math.Cos(radians);
        var cx = (width - 1) / 2.0;
        var cy = (height - 1) / 2.0;

        Parallel.For(0, height, y =>
        {
            var dy = y - cy;
            for (var x = 0; x < width; x++)
            {
                // Inverse mapping: where in the source does this target pixel come from?
                var dx = x - cx;
                var sx = cos * dx + sin * dy + cx;
                var sy = -sin * dx + cos * dy + cy;
                Sample(bgra, width, height, sx, sy, result, (y * width + x) * 4);
            }
        });
        return result;
    }

    /// <summary>Bilinear sample; outside the image counts as white paper.</summary>
    private static void Sample(byte[] src, int width, int height, double x, double y, byte[] dst, int at)
    {
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;

        for (var c = 0; c < 4; c++)
        {
            var top = Lerp(Pixel(src, width, height, x0, y0, c), Pixel(src, width, height, x0 + 1, y0, c), fx);
            var bottom = Lerp(Pixel(src, width, height, x0, y0 + 1, c), Pixel(src, width, height, x0 + 1, y0 + 1, c), fx);
            dst[at + c] = (byte)Math.Clamp(Math.Round(Lerp(top, bottom, fy)), 0, 255);
        }
    }

    private static double Pixel(byte[] src, int width, int height, int x, int y, int channel) =>
        (uint)x < (uint)width && (uint)y < (uint)height ? src[(y * width + x) * 4 + channel] : 255;

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
