using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Saves pages as JPEG, PNG or a multi-page TIFF, turned upright as they are shown.</summary>
/// <remarks>
/// Every file is written next to its target first and then moved into place, so a failed or cancelled
/// save never leaves a half-written file and never destroys an existing file of the same name.
/// </remarks>
internal sealed class ImageFileExporter : IImageExporter
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ExportAsync(
        IReadOnlyList<ScannedPage> pages, string path, DocumentFormat format, ImageQuality quality, CancellationToken cancellationToken)
    {
        if (format == DocumentFormat.Tiff)
        {
            var tiff = await PageEncoder.EncodeTiffAsync(pages, quality, cancellationToken);
            await WriteAsync(path, tiff, cancellationToken);
            return [path];
        }

        var files = new List<string>(pages.Count);
        for (var i = 0; i < pages.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = pages.Count == 1 ? path : Numbered(path, i + 1, pages.Count);
            var image = await PageEncoder.EncodeAsync(pages[i], format, quality, upright: true, cancellationToken);
            await WriteAsync(target, image.Bytes, cancellationToken);
            files.Add(target);
        }
        return files;
    }

    /// <inheritdoc />
    public async Task<long> MeasureAsync(ScannedPage page, DocumentFormat format, ImageQuality quality, CancellationToken cancellationToken)
    {
        if (format == DocumentFormat.Tiff) return (await PageEncoder.EncodeTiffAsync([page], quality, cancellationToken)).LongLength;
        // A PDF embeds the page as a JPEG in the scan's orientation, so measure exactly that.
        var asImage = format.IsPdf() ? DocumentFormat.Jpeg : format;
        return (await PageEncoder.EncodeAsync(page, asImage, quality, upright: !format.IsPdf(), cancellationToken)).Bytes.LongLength;
    }

    /// <summary>
    /// "Letter.jpg" → "Letter-01.jpg" for page 1 of 12. The number is padded to the width of the page
    /// count, so the files sort in page order in Explorer and elsewhere.
    /// </summary>
    internal static string Numbered(string path, int number, int count)
    {
        var digits = count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        var name = Path.GetFileNameWithoutExtension(path) + "-" + number.ToString("D" + digits, System.Globalization.CultureInfo.InvariantCulture);
        return Path.Combine(Path.GetDirectoryName(path) ?? "", name + Path.GetExtension(path));
    }

    /// <summary>Writes via a temporary file next to the target and moves it into place.</summary>
    private static async Task WriteAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        var temp = path + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, bytes, cancellationToken);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}
