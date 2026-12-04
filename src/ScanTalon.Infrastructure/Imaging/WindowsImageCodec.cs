using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Reads and writes images with Windows' own codecs (Windows.Graphics.Imaging); no extra libraries.</summary>
internal static class WindowsImageCodec
{
    public sealed record Bgra(byte[] Pixels, int Width, int Height);

    /// <summary>Decodes to BGRA, optionally scaled down so the image is at most <paramref name="maxWidth"/> wide.</summary>
    public static async Task<Bgra> LoadBgraAsync(string path, int? maxWidth, CancellationToken cancellationToken)
    {
        using var stream = await OpenAsync(path, cancellationToken);
        var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken);

        var width = (int)decoder.OrientedPixelWidth;
        var height = (int)decoder.OrientedPixelHeight;
        var transform = new BitmapTransform();
        if (maxWidth is { } max && width > max)
        {
            height = (int)Math.Round(height * (double)max / width);
            width = max;
            transform.ScaledWidth = (uint)width;
            transform.ScaledHeight = (uint)height;
            transform.InterpolationMode = BitmapInterpolationMode.Fant; // area average: good for shrinking
        }

        var data = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(cancellationToken);
        return new Bgra(data.DetachPixelData(), width, height);
    }

    public static async Task<GrayImage> LoadGrayAsync(string path, int maxWidth, CancellationToken cancellationToken)
    {
        var bgra = await LoadBgraAsync(path, maxWidth, cancellationToken);
        return GrayImage.FromBgra(bgra.Pixels, bgra.Width, bgra.Height);
    }

    /// <summary>Decodes for OCR, turned like the page is shown and scaled down to at most <paramref name="maxSide"/> pixels.</summary>
    /// <returns>The bitmap and how much it was scaled (1 = full size).</returns>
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
            InterpolationMode = BitmapInterpolationMode.Fant,
            Rotation = rotation switch
            {
                90 => BitmapRotation.Clockwise90Degrees,
                180 => BitmapRotation.Clockwise180Degrees,
                270 => BitmapRotation.Clockwise270Degrees,
                _ => BitmapRotation.None
            }
        };

        var bitmap = await decoder.GetSoftwareBitmapAsync(
            // Bgra8/premultiplied is what both the decoder and the OCR engine accept everywhere.
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(cancellationToken);
        return (bitmap, scale);
    }

    public static async Task SaveJpegAsync(Bgra image, int dpi, string path, CancellationToken cancellationToken)
    {
        var temp = path + ".tmp";
        await using (var file = File.Create(temp))
        using (var stream = file.AsRandomAccessStream())
        {
            var options = new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue(0.9, Windows.Foundation.PropertyType.Single) };
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, options).AsTask(cancellationToken);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)image.Width, (uint)image.Height, dpi, dpi, image.Pixels);
            await encoder.FlushAsync().AsTask(cancellationToken);
        }
        File.Move(temp, path, overwrite: true);
    }

    private static async Task<IRandomAccessStream> OpenAsync(string path, CancellationToken cancellationToken)
    {
        // Read into memory so the file is not held open (it may be deleted or replaced right after).
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        return new MemoryStream(bytes, writable: false).AsRandomAccessStream();
    }
}
