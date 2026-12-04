using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Reads and writes images with Windows' own codecs (Windows.Graphics.Imaging); no extra libraries.</summary>
/// <remarks>
/// The WinRT codecs ship with Windows, handle the scanner's JPEGs well, and produce exactly the
/// <see cref="SoftwareBitmap"/> the Windows OCR engine needs, so no third-party imaging library is required.
/// Colour management is turned off everywhere: scanner JPEGs are plain sRGB and conversion would only cost time.
/// </remarks>
internal static class WindowsImageCodec
{
    /// <summary>Decoded pixels in 32-bit BGRA order, row by row.</summary>
    /// <param name="Pixels">4 bytes per pixel: blue, green, red, alpha.</param>
    /// <param name="Width">Width in pixels.</param>
    /// <param name="Height">Height in pixels.</param>
    public sealed record Bgra(byte[] Pixels, int Width, int Height);

    /// <summary>Decodes to BGRA, optionally scaled down so the image is at most <paramref name="maxWidth"/> wide.</summary>
    /// <param name="path">The image file.</param>
    /// <param name="maxWidth">The largest width wanted, or null for full size. Images are never scaled up.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>The pixels and their size after scaling.</returns>
    public static async Task<Bgra> LoadBgraAsync(string path, int? maxWidth, CancellationToken cancellationToken)
    {
        using var stream = await OpenAsync(path, cancellationToken);
        var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken);

        // The stored size, not the "oriented" one: the pixels are fetched with IgnoreExifOrientation
        // below, and a JPEG with an EXIF rotation would otherwise get its width and height swapped.
        var width = (int)decoder.PixelWidth;
        var height = (int)decoder.PixelHeight;
        var transform = new BitmapTransform();
        if (maxWidth is { } max && width > max)
        {
            // Keep the aspect ratio.
            height = (int)Math.Round(height * (double)max / width);
            width = max;
            transform.ScaledWidth = (uint)width;
            transform.ScaledHeight = (uint)height;
            transform.InterpolationMode = BitmapInterpolationMode.Fant; // area average: good for shrinking
        }

        // Alpha is ignored: JPEGs have none, and straight BGRA is what the pixel code expects.
        var data = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(cancellationToken);
        return new Bgra(data.DetachPixelData(), width, height);
    }

    /// <summary>Decodes to grayscale for analysis, scaled down to at most <paramref name="maxWidth"/> pixels wide.</summary>
    /// <param name="path">The image file.</param>
    /// <param name="maxWidth">The largest width wanted.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>The grayscale image.</returns>
    public static async Task<GrayImage> LoadGrayAsync(string path, int maxWidth, CancellationToken cancellationToken)
    {
        var bgra = await LoadBgraAsync(path, maxWidth, cancellationToken);
        return GrayImage.FromBgra(bgra.Pixels, bgra.Width, bgra.Height);
    }

    /// <summary>Decodes for OCR, turned like the page is shown and scaled down to at most <paramref name="maxSide"/> pixels.</summary>
    /// <param name="path">The image file.</param>
    /// <param name="rotation">The page's rotation in degrees clockwise: 0, 90, 180 or 270 (anything else counts as 0).</param>
    /// <param name="maxSide">The largest width or height wanted. Images are never scaled up.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>
    /// The bitmap and how much it was scaled (1 = full size). Divide OCR coordinates by the scale to get
    /// back to full-size pixels. The caller owns and must dispose the bitmap.
    /// </returns>
    public static async Task<(SoftwareBitmap Bitmap, double Scale)> LoadForOcrAsync(string path, int rotation, int maxSide, CancellationToken cancellationToken)
    {
        using var stream = await OpenAsync(path, cancellationToken);
        var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken);

        var longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
        var scale = longest > maxSide ? (double)maxSide / longest : 1.0;
        var transform = new BitmapTransform
        {
            // Scaling is applied before rotation, so it uses the unrotated size.
            ScaledWidth = (uint)Math.Round(decoder.PixelWidth * scale),
            ScaledHeight = (uint)Math.Round(decoder.PixelHeight * scale),
            // Fant (area averaging) keeps thin strokes readable when shrinking, unlike nearest-neighbour.
            InterpolationMode = BitmapInterpolationMode.Fant,
            // OCR reads lines left to right, so the page must be upright, as the user turned it.
            Rotation = rotation switch
            {
                90 => BitmapRotation.Clockwise90Degrees,
                180 => BitmapRotation.Clockwise180Degrees,
                270 => BitmapRotation.Clockwise270Degrees,
                _ => BitmapRotation.None
            }
        };

        var bitmap = await decoder.GetSoftwareBitmapAsync(
            // Bgra8/premultiplied is what both the decoder and the OCR engine accept everywhere; asking for it
            // explicitly avoids depending on whatever native format the decoder would pick for a given JPEG.
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(cancellationToken);
        return (bitmap, scale);
    }

    /// <summary>Encodes BGRA pixels as a JPEG (quality 90%) with the given resolution in its metadata.</summary>
    /// <param name="image">The pixels to write.</param>
    /// <param name="dpi">The resolution to record, so other programs show the page at its real size.</param>
    /// <param name="path">The target file; replaced if it exists.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <remarks>
    /// The image is written to <c>{path}.tmp</c> and then moved over the target, so a reader never sees a
    /// half-written file and a failed save leaves the old file intact.
    /// </remarks>
    public static async Task SaveJpegAsync(Bgra image, int dpi, string path, CancellationToken cancellationToken)
    {
        var temp = path + ".tmp";
        try
        {
            await WriteJpegAsync(image, dpi, temp, cancellationToken);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            // Cancelled or failed: nothing else knows the temporary file, so remove it here.
            File.Delete(temp);
            throw;
        }
    }

    /// <summary>Encodes <paramref name="image"/> as a JPEG into <paramref name="file"/>.</summary>
    private static async Task WriteJpegAsync(Bgra image, int dpi, string file, CancellationToken cancellationToken)
    {
        await using (var output = File.Create(file))
        using (var stream = output.AsRandomAccessStream())
        {
            // 0.9: a good balance between quality and file size for scanned documents.
            var options = new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue(0.9, Windows.Foundation.PropertyType.Single) };
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, options).AsTask(cancellationToken);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)image.Width, (uint)image.Height, dpi, dpi, image.Pixels);
            await encoder.FlushAsync().AsTask(cancellationToken);
        }
    }

    /// <summary>Reads the whole file into memory and wraps it as a WinRT stream for the decoder.</summary>
    private static async Task<IRandomAccessStream> OpenAsync(string path, CancellationToken cancellationToken)
    {
        // Read into memory so the file is not held open (it may be deleted or replaced right after).
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        return new MemoryStream(bytes, writable: false).AsRandomAccessStream();
    }
}
