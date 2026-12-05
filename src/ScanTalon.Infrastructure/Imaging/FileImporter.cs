using Windows.Graphics.Imaging;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Reads pictures (JPEG, PNG, TIFF, BMP, GIF) and PDFs into page images, with Windows' own codecs and
/// PDF renderer.
/// </summary>
/// <remarks>
/// <para>
/// Every page is stored as a JPEG, like a scanned page, so the rest of the app (rotation, OCR, export)
/// treats it the same. Phone photos are turned upright by their EXIF orientation first.
/// </para>
/// <para>
/// The resolution is taken from the file when it names a plausible one; screen pictures and photos
/// usually say 72 or 96 dpi, which would make an A4 photo a metre wide in a PDF, so those get
/// <see cref="FallbackDpi"/>. PDF pages are rendered at <see cref="PdfDpi"/>, as a scanner would.
/// </para>
/// </remarks>
internal sealed class FileImporter : IFileImporter
{
    /// <summary>Resolution for PDF pages: sharp text and the same as a normal document scan.</summary>
    internal const int PdfDpi = 300;

    /// <summary>Resolution assumed when the picture names none, or a screen resolution.</summary>
    internal const int FallbackDpi = 300;

    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".jfif", ".png", ".tif", ".tiff", ".bmp", ".gif" };

    /// <inheritdoc />
    public bool CanImport(string path)
    {
        var extension = Path.GetExtension(path);
        return Pictures.Contains(extension) || extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ImportedImage>> ImportAsync(string path, Func<string> newPath, CancellationToken cancellationToken)
    {
        if (!CanImport(path)) throw new DomainException(ErrorCode.FileNotSupported, Path.GetFileName(path));
        if (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            var pages = await PdfPageRenderer.RenderAsync(path, PdfDpi, _ => newPath(), cancellationToken);
            return pages.Select(p => new ImportedImage(p.Path, p.Resolution)).ToList();
        }
        return await ImportPictureAsync(path, newPath, cancellationToken);
    }

    /// <summary>Every frame of the picture (several in a multi-page TIFF), upright, as JPEG.</summary>
    private static async Task<IReadOnlyList<ImportedImage>> ImportPictureAsync(string path, Func<string> newPath, CancellationToken cancellationToken)
    {
        BitmapDecoder decoder;
        Windows.Storage.Streams.IRandomAccessStream stream;
        try
        {
            stream = new MemoryStream(await File.ReadAllBytesAsync(path, cancellationToken)).AsRandomAccessStream();
            decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken);
        }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException or OperationCanceledException))
        {
            throw new DomainException(ErrorCode.FileNotSupported, Path.GetFileName(path));
        }

        using (stream)
        {
            var images = new List<ImportedImage>((int)decoder.FrameCount);
            for (uint i = 0; i < decoder.FrameCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var frame = await decoder.GetFrameAsync(i).AsTask(cancellationToken);
                var data = await frame.GetPixelDataAsync(
                    BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, new BitmapTransform(),
                    ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb).AsTask(cancellationToken);
                var pixels = data.DetachPixelData();
                OnWhite(pixels);
                var dpi = (int)Math.Round(frame.DpiX) is var d && d >= 100 && d <= 2400 ? d : FallbackDpi;
                var target = newPath();
                await WindowsImageCodec.SaveJpegAsync(
                    new WindowsImageCodec.Bgra(pixels, (int)frame.OrientedPixelWidth, (int)frame.OrientedPixelHeight), dpi, target, cancellationToken);
                images.Add(new ImportedImage(target, dpi));
            }
            return images;
        }
    }

    /// <summary>
    /// Puts transparent parts (PNG, GIF) on white paper rather than black: JPEG has no transparency.
    /// The pixels are premultiplied, so adding the missing share of white is enough.
    /// </summary>
    private static void OnWhite(byte[] bgra)
    {
        for (var i = 0; i < bgra.Length; i += 4)
        {
            var missing = 255 - bgra[i + 3];
            if (missing == 0) continue;
            bgra[i] = (byte)(bgra[i] + missing);
            bgra[i + 1] = (byte)(bgra[i + 1] + missing);
            bgra[i + 2] = (byte)(bgra[i + 2] + missing);
            bgra[i + 3] = 255;
        }
    }
}
