namespace ScanTalon.Simulator;

/// <summary>A BGRA pixel buffer with the few drawing operations the simulated pages need.</summary>
/// <param name="width">Width in pixels.</param>
/// <param name="height">Height in pixels.</param>
internal sealed class Canvas(int width, int height)
{
    /// <summary>Width in pixels.</summary>
    public int Width { get; } = width;

    /// <summary>Height in pixels.</summary>
    public int Height { get; } = height;

    /// <summary>4 bytes per pixel (blue, green, red, alpha), row by row.</summary>
    public byte[] Pixels { get; } = new byte[width * height * 4];

    /// <summary>Fills an axis-aligned rectangle; parts outside the canvas are skipped.</summary>
    public void Fill(int x, int y, int w, int h, (int R, int G, int B) color)
    {
        var x0 = Math.Max(0, x);
        var y0 = Math.Max(0, y);
        var x1 = Math.Min(Width, x + w);
        var y1 = Math.Min(Height, y + h);
        for (var row = y0; row < y1; row++)
        for (var col = x0; col < x1; col++)
            Set(col, row, color.R, color.G, color.B);
    }

    /// <summary>
    /// Fills a rectangle centred on (<paramref name="cx"/>, <paramref name="cy"/>) and turned clockwise by
    /// <paramref name="degrees"/>, with a gradient from the colour to a lighter shade, like a photo.
    /// </summary>
    public void FillTurned(double cx, double cy, double w, double h, double degrees, (int R, int G, int B) color)
    {
        var radians = degrees * Math.PI / 180;
        var (sin, cos) = Math.SinCos(radians);
        var reach = Math.Sqrt(w * w + h * h) / 2;
        for (var y = (int)Math.Max(0, cy - reach); y < Math.Min(Height, cy + reach); y++)
        for (var x = (int)Math.Max(0, cx - reach); x < Math.Min(Width, cx + reach); x++)
        {
            // Turn the pixel back into the rectangle's own coordinates and test whether it lies inside.
            var dx = x - cx;
            var dy = y - cy;
            var u = cos * dx + sin * dy;
            var v = -sin * dx + cos * dy;
            if (Math.Abs(u) > w / 2 || Math.Abs(v) > h / 2) continue;

            var t = (u / w + 0.5) * 0.6; // 0 at the left edge, 0.6 at the right: lighter towards the right
            Set(x, y, Mix(color.R, t), Mix(color.G, t), Mix(color.B, t));
        }
    }

    /// <summary>Turns every pixel into its gray value (BT.601 weights), for grayscale jobs.</summary>
    public void ToGray()
    {
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            var gray = (byte)((Pixels[i] * 29 + Pixels[i + 1] * 150 + Pixels[i + 2] * 77) >> 8);
            Pixels[i] = Pixels[i + 1] = Pixels[i + 2] = gray;
        }
    }

    /// <summary>Sets one opaque pixel.</summary>
    private void Set(int x, int y, int r, int g, int b)
    {
        var i = (y * Width + x) * 4;
        Pixels[i] = (byte)b;
        Pixels[i + 1] = (byte)g;
        Pixels[i + 2] = (byte)r;
        Pixels[i + 3] = 255;
    }

    /// <summary>Moves a colour channel <paramref name="t"/> of the way towards white.</summary>
    private static int Mix(int channel, double t) => (int)(channel + (255 - channel) * t);
}
