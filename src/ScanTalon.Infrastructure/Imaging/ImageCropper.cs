using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Copies a rectangle out of a BGRA image.</summary>
/// <remarks>
/// A crop keeps the pixels exactly as scanned: rows are copied as they are, without interpolation, so
/// text stays as sharp as it was. Rotated cuts (photos) use <see cref="ImageRotator.Cut"/> instead.
/// </remarks>
internal static class ImageCropper
{
    /// <summary>Returns the part of the image inside <paramref name="area"/>.</summary>
    /// <param name="bgra">The pixels, 4 bytes each, row by row.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="area">The part to keep, in fractions of the image; clamped to the image, and at least one pixel.</param>
    /// <returns>The pixels of the part and its size.</returns>
    public static (byte[] Pixels, int Width, int Height) Crop(byte[] bgra, int width, int height, PageArea area)
    {
        var x0 = Math.Clamp((int)Math.Round(area.Left * width), 0, width - 1);
        var y0 = Math.Clamp((int)Math.Round(area.Top * height), 0, height - 1);
        var x1 = Math.Clamp((int)Math.Round((area.Left + area.Width) * width), x0 + 1, width);
        var y1 = Math.Clamp((int)Math.Round((area.Top + area.Height) * height), y0 + 1, height);
        int w = x1 - x0, h = y1 - y0;

        var result = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            Buffer.BlockCopy(bgra, ((y0 + y) * width + x0) * 4, result, y * w * 4, w * 4);
        return (result, w, h);
    }
}
