namespace ScanTalon.Infrastructure.Imaging;

/// <summary>An 8-bit grayscale image, row by row, 0 = black.</summary>
internal sealed class GrayImage
{
    public GrayImage(int width, int height, byte[] pixels)
    {
        if (pixels.Length != width * height) throw new ArgumentException("Feil antall piksler.", nameof(pixels));
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public byte this[int x, int y] => Pixels[y * Width + x];

    public static GrayImage FromBgra(byte[] bgra, int width, int height)
    {
        var gray = new byte[width * height];
        for (int i = 0, j = 0; i < gray.Length; i++, j += 4)
        {
            // ITU-R BT.601 luma, integer arithmetic.
            gray[i] = (byte)((bgra[j] * 29 + bgra[j + 1] * 150 + bgra[j + 2] * 77) >> 8);
        }
        return new GrayImage(width, height, gray);
    }

    /// <summary>The luminance of the paper: a high percentile, so ink and dark borders do not pull it down.</summary>
    public byte PaperLevel(Rect area)
    {
        Span<int> histogram = stackalloc int[256];
        var count = 0;
        for (var y = area.Top; y < area.Bottom; y += 2)
        for (var x = area.Left; x < area.Right; x += 2)
        {
            histogram[this[x, y]]++;
            count++;
        }

        var target = count * 0.05; // 95th percentile
        var seen = 0;
        for (var level = 255; level > 0; level--)
        {
            seen += histogram[level];
            if (seen >= target) return (byte)level;
        }
        return 255;
    }

    /// <summary>The image without a border of <paramref name="fraction"/> on every side, where scanners leave shadows and edges.</summary>
    public Rect Inner(double fraction)
    {
        var mx = (int)(Width * fraction);
        var my = (int)(Height * fraction);
        return new Rect(mx, my, Width - mx, Height - my);
    }

    internal readonly record struct Rect(int Left, int Top, int Right, int Bottom)
    {
        public int Area => Math.Max(0, Right - Left) * Math.Max(0, Bottom - Top);
    }
}
