using System.Runtime.InteropServices.WindowsRuntime;
using ScanTalon.Domain.Documents;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>An encoded page image.</summary>
/// <param name="Bytes">The encoded file contents.</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="Dpi">The resolution of the encoded image; lower than the scan's when it was scaled down.</param>
internal sealed record EncodedImage(byte[] Bytes, int Width, int Height, double Dpi);

/// <summary>
/// Re-encodes scanned pages for saving: recompressed for a smaller file, scaled down for
/// <see cref="ImageQuality.Small"/>, turned upright for image files, and as JPEG, PNG or TIFF frames.
/// </summary>
/// <remarks>
/// Uses Windows' own codecs (Windows.Graphics.Imaging), like the rest of the imaging code. Colour
/// management is off: scanner JPEGs are plain sRGB.
/// </remarks>
internal static class PageEncoder
{
    /// <summary>The highest resolution kept for <see cref="ImageQuality.Small"/>: readable on screen and printable.</summary>
    public const int SmallDpi = 150;

    /// <summary>The JPEG quality (0–1) for each <see cref="ImageQuality"/>. Original keeps the scanner's own file.</summary>
    public static double JpegQuality(ImageQuality quality) => quality switch
    {
        ImageQuality.Balanced => 0.7,
        ImageQuality.Small => 0.6,
        _ => 0.92
    };

    /// <summary>How much the page is scaled: 1, or less for <see cref="ImageQuality.Small"/> above <see cref="SmallDpi"/>.</summary>
    public static double Scale(ScannedPage page, ImageQuality quality) =>
        quality == ImageQuality.Small && page.Resolution > SmallDpi ? (double)SmallDpi / page.Resolution : 1.0;

    /// <summary>Encodes a page as JPEG or PNG.</summary>
    /// <param name="page">The page.</param>
    /// <param name="format">JPEG or PNG (anything else is treated as JPEG).</param>
    /// <param name="quality">Compression and scaling.</param>
    /// <param name="upright">Apply the page's rotation to the pixels (image files); false keeps the scan's orientation (PDF turns it itself).</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The encoded image. An unchanged JPEG is returned as the original bytes, without re-encoding.</returns>
    public static async Task<EncodedImage> EncodeAsync(ScannedPage page, DocumentFormat format, ImageQuality quality, bool upright, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(page.ImagePath, cancellationToken);

        // Nothing to change: keep the scanner's JPEG byte for byte (no generation loss, no time spent).
        if (format != DocumentFormat.Png && quality == ImageQuality.Original && (!upright || page.Rotation == 0) && bytes is [0xFF, 0xD8, ..])
        {
            using var input = new MemoryStream(bytes, writable: false).AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(input).AsTask(cancellationToken);
            return new EncodedImage(bytes, (int)decoder.PixelWidth, (int)decoder.PixelHeight, page.Resolution);
        }

        var (pixels, width, height, scale) = await DecodeAsync(bytes, page, quality, upright, cancellationToken);
        var dpi = page.Resolution * scale;

        using var stream = new InMemoryRandomAccessStream();
        var encoder = format == DocumentFormat.Png
            ? await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream).AsTask(cancellationToken)
            : await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream, JpegOptions(quality)).AsTask(cancellationToken);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)width, (uint)height, dpi, dpi, pixels);
        await encoder.FlushAsync().AsTask(cancellationToken);
        return new EncodedImage(await ReadAllAsync(stream, cancellationToken), width, height, dpi);
    }

    /// <summary>Writes the pages as one multi-page TIFF (LZW compression), each turned upright.</summary>
    /// <param name="pages">The pages in order.</param>
    /// <param name="quality">Only the scaling of <see cref="ImageQuality.Small"/> applies: TIFF is lossless.</param>
    /// <param name="cancellationToken">Cancels between pages.</param>
    /// <returns>The TIFF file contents.</returns>
    public static async Task<byte[]> EncodeTiffAsync(IReadOnlyList<ScannedPage> pages, ImageQuality quality, CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        // LZW (WIC option value 4) is lossless and read by every TIFF reader, including fax and archive software.
        var options = new BitmapPropertySet { ["TiffCompressionMethod"] = new BitmapTypedValue((byte)4, Windows.Foundation.PropertyType.UInt8) };
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.TiffEncoderId, stream, options).AsTask(cancellationToken);
        for (var i = 0; i < pages.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (i > 0) await encoder.GoToNextFrameAsync().AsTask(cancellationToken);
            var bytes = await File.ReadAllBytesAsync(pages[i].ImagePath, cancellationToken);
            var (pixels, width, height, scale) = await DecodeAsync(bytes, pages[i], quality, upright: true, cancellationToken);
            var dpi = pages[i].Resolution * scale;
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)width, (uint)height, dpi, dpi, pixels);
        }
        await encoder.FlushAsync().AsTask(cancellationToken);
        return await ReadAllAsync(stream, cancellationToken);
    }

    /// <summary>Decodes to BGRA, scaled for the quality and optionally turned by the page's rotation.</summary>
    private static async Task<(byte[] Pixels, int Width, int Height, double Scale)> DecodeAsync(
        byte[] bytes, ScannedPage page, ImageQuality quality, bool upright, CancellationToken cancellationToken)
    {
        using var input = new MemoryStream(bytes, writable: false).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(input).AsTask(cancellationToken);
        var scale = Scale(page, quality);
        var rotation = upright ? page.Rotation : 0;
        var transform = new BitmapTransform
        {
            // Scaling is applied before rotation, so it uses the unrotated size.
            ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.PixelWidth * scale)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.PixelHeight * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant, // area averaging keeps thin strokes when shrinking
            Rotation = rotation switch
            {
                90 => BitmapRotation.Clockwise90Degrees,
                180 => BitmapRotation.Clockwise180Degrees,
                270 => BitmapRotation.Clockwise270Degrees,
                _ => BitmapRotation.None
            }
        };
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(cancellationToken);

        var sideways = rotation is 90 or 270;
        var width = (int)(sideways ? transform.ScaledHeight : transform.ScaledWidth);
        var height = (int)(sideways ? transform.ScaledWidth : transform.ScaledHeight);
        return (data.DetachPixelData(), width, height, scale);
    }

    /// <summary>The encoder option for the JPEG quality.</summary>
    private static BitmapPropertySet JpegOptions(ImageQuality quality) =>
        new() { ["ImageQuality"] = new BitmapTypedValue(JpegQuality(quality), Windows.Foundation.PropertyType.Single) };

    /// <summary>Copies an in-memory WinRT stream to a byte array.</summary>
    private static async Task<byte[]> ReadAllAsync(IRandomAccessStream stream, CancellationToken cancellationToken)
    {
        var bytes = new byte[stream.Size];
        stream.Seek(0);
        await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None).AsTask(cancellationToken);
        return bytes;
    }
}
