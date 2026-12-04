namespace ScanTalon.Infrastructure.Imaging;

/// <summary>An 8-bit grayscale image stored row by row (top row first); 0 is black and 255 white.</summary>
/// <remarks>The page analysis (blank-page and skew detection) works on this simple format, not on WinRT bitmaps.</remarks>
internal sealed class GrayImage
{
    /// <summary>Wraps existing pixel data without copying it.</summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="pixels">The luminance values, <paramref name="width"/> × <paramref name="height"/> bytes, row by row.</param>
    /// <exception cref="ArgumentException">The array does not have exactly width × height bytes.</exception>
    public GrayImage(int width, int height, byte[] pixels)
    {
        if (pixels.Length != width * height) throw new ArgumentException("The pixel count does not match width × height.", nameof(pixels));
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>The luminance values, row by row.</summary>
    public byte[] Pixels { get; }

    /// <summary>The luminance at column <paramref name="x"/>, row <paramref name="y"/>. Not bounds-checked beyond the array itself.</summary>
    public byte this[int x, int y] => Pixels[y * Width + x];

    /// <summary>Converts 32-bit BGRA pixels (as decoded by Windows) to grayscale. Alpha is ignored.</summary>
    /// <param name="bgra">The pixels, 4 bytes each in the order blue, green, red, alpha.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <returns>A new grayscale image of the same size.</returns>
    public static GrayImage FromBgra(byte[] bgra, int width, int height)
    {
        var gray = new byte[width * height];
        for (int i = 0, j = 0; i < gray.Length; i++, j += 4)
        {
            // ITU-R BT.601 luma (0.114 B + 0.587 G + 0.299 R) in integer arithmetic: the weights are
            // scaled by 256 (29 + 150 + 77 = 256) and the result shifted back.
            gray[i] = (byte)((bgra[j] * 29 + bgra[j + 1] * 150 + bgra[j + 2] * 77) >> 8);
        }
        return new GrayImage(width, height, gray);
    }

    /// <summary>
    /// The luminance of the paper: the 95th percentile of the area, so ink and dark borders do not pull it down
    /// while a few over-bright pixels (glare, noise) do not push it up.
    /// </summary>
    /// <param name="area">The part of the image to measure, usually <see cref="Inner"/>.</param>
    /// <returns>The paper level, 255 for an empty area.</returns>
    public byte PaperLevel(Rect area)
    {
        Span<int> histogram = stackalloc int[256];
        var count = 0;
        // Every second pixel in both directions is plenty for a histogram and four times faster.
        for (var y = area.Top; y < area.Bottom; y += 2)
        for (var x = area.Left; x < area.Right; x += 2)
        {
            histogram[this[x, y]]++;
            count++;
        }

        // Walk down from white until 5% of the samples are at or above the level: the 95th percentile.
        var target = count * 0.05;
        var seen = 0;
        for (var level = 255; level > 0; level--)
        {
            seen += histogram[level];
            if (seen >= target) return (byte)level;
        }
        return 255;
    }

    /// <summary>The image without a border of <paramref name="fraction"/> on every side, where scanners leave shadows and edges.</summary>
    /// <param name="fraction">The border as a share of the width (left/right) and height (top/bottom), e.g. 0.04.</param>
    /// <returns>The inner rectangle.</returns>
    public Rect Inner(double fraction)
    {
        var mx = (int)(Width * fraction);
        var my = (int)(Height * fraction);
        return new Rect(mx, my, Width - mx, Height - my);
    }

    /// <summary>A pixel rectangle; <see cref="Right"/> and <see cref="Bottom"/> are exclusive.</summary>
    /// <param name="Left">First column inside the rectangle.</param>
    /// <param name="Top">First row inside the rectangle.</param>
    /// <param name="Right">First column after the rectangle.</param>
    /// <param name="Bottom">First row after the rectangle.</param>
    internal readonly record struct Rect(int Left, int Top, int Right, int Bottom)
    {
        /// <summary>Number of pixels in the rectangle; 0 when it is empty or inverted.</summary>
        public int Area => Math.Max(0, Right - Left) * Math.Max(0, Bottom - Top);
    }
}
