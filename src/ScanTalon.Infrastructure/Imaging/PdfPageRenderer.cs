using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;
using ScanTalon.Domain;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Renders the pages of a PDF file to JPEG images with Windows' own PDF renderer.</summary>
/// <remarks>
/// Windows.Data.Pdf is part of Windows 10 and later, so reading PDFs needs no extra library. Pages are
/// rendered on white, as a scanner would see the paper, at the requested resolution.
/// </remarks>
internal static class PdfPageRenderer
{
    /// <summary>A rendered page: its JPEG file and the resolution it was rendered at.</summary>
    /// <param name="Path">The JPEG file.</param>
    /// <param name="Resolution">Dots per inch.</param>
    internal sealed record RenderedPage(string Path, int Resolution);

    /// <summary>Renders every page of <paramref name="pdfPath"/>.</summary>
    /// <param name="pdfPath">The PDF file.</param>
    /// <param name="resolution">Dots per inch to render at.</param>
    /// <param name="targetFor">The JPEG file to write for the page with the given zero-based index.</param>
    /// <param name="cancellationToken">Cancels between pages.</param>
    /// <returns>The pages, in order.</returns>
    /// <exception cref="DomainException">The file is not a PDF Windows can read, or is password protected.</exception>
    public static async Task<IReadOnlyList<RenderedPage>> RenderAsync(
        string pdfPath, int resolution, Func<int, string> targetFor, CancellationToken cancellationToken)
    {
        PdfDocument pdf;
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(pdfPath));
            pdf = await PdfDocument.LoadFromFileAsync(file);
        }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException or OperationCanceledException))
        {
            throw new DomainException(ErrorCode.PdfCannotBeOpened, Path.GetFileName(pdfPath));
        }

        var pages = new List<RenderedPage>((int)pdf.PageCount);
        for (uint i = 0; i < pdf.PageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var page = pdf.GetPage(i);
            // Page sizes are in device-independent pixels of 1/96 inch.
            var options = new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Max(1, Math.Round(page.Size.Width / 96 * resolution)),
                DestinationHeight = (uint)Math.Max(1, Math.Round(page.Size.Height / 96 * resolution)),
                BitmapEncoderId = BitmapEncoder.JpegEncoderId
            };
            var target = targetFor((int)i);
            using (var stream = new InMemoryRandomAccessStream())
            {
                await page.RenderToStreamAsync(stream, options);
                await using var output = File.Create(target);
                await stream.AsStreamForRead().CopyToAsync(output, cancellationToken);
            }
            pages.Add(new RenderedPage(target, resolution));
        }
        return pages;
    }
}
