using System.Collections.Concurrent;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using MediatR;

namespace ScanTalon.Application.Documents.Queries;

/// <summary>Estimates how large the saved file(s) will be with the given format and quality.</summary>
/// <param name="Format">The format to save in.</param>
/// <param name="Quality">The image quality.</param>
/// <param name="Searchable">Whether a PDF gets a text layer, which adds a little per page.</param>
public sealed record EstimateSizeQuery(DocumentFormat Format, ImageQuality Quality, bool Searchable) : IRequest<long?>;

/// <summary>Handles <see cref="EstimateSizeQuery"/>.</summary>
/// <remarks>
/// <para>
/// Encoding every page would take as long as saving, so one page (the first) is encoded in the chosen
/// format and quality, and the ratio of its encoded size to its scanned size is applied to all pages.
/// Pages of one scan are much alike, so this is close enough for "about 2.4 MB".
/// </para>
/// <para>
/// Measurements are kept per page image, format and quality: the estimate is asked for again whenever
/// the document or the choices change, and the first page rarely changes.
/// </para>
/// </remarks>
internal sealed class EstimateSizeHandler(IDocumentSession session, IImageExporter images, SizeMeasurements measurements)
    : IRequestHandler<EstimateSizeQuery, long?>
{
    /// <summary>A PDF's own structure per page (page object, image header, cross-reference entry).</summary>
    private const long PdfOverheadPerPage = 1_500;

    /// <summary>A text layer per page: an embedded font subset shared by all pages, and the words.</summary>
    private const long TextLayerPerPage = 8_000;

    /// <summary>Encodes the first page and scales the result to the whole document.</summary>
    /// <param name="request">The format, quality and whether the PDF is searchable.</param>
    /// <param name="cancellationToken">Cancels the measurement.</param>
    /// <returns>The estimated bytes, or null for an empty document or when the images cannot be read.</returns>
    public async Task<long?> Handle(EstimateSizeQuery request, CancellationToken cancellationToken)
    {
        List<ScannedPage> pages;
        lock (session.Lock) pages = session.Document.Pages.ToList();
        if (pages.Count == 0) return null;

        long scanned;
        try
        {
            scanned = pages.Sum(p => new FileInfo(p.ImagePath).Length);
        }
        catch (IOException)
        {
            return null; // a page was deleted from disk meanwhile; the next change asks again
        }

        var perPage = request.Format.IsPdf() ? PdfOverheadPerPage + (request.Searchable ? TextLayerPerPage : 0) : 0;
        // As scanned, a PDF embeds the JPEGs byte for byte: nothing to measure.
        if (request.Format.IsPdf() && request.Quality == ImageQuality.Original) return scanned + perPage * pages.Count;

        var sample = pages[0];
        var key = (sample.ImagePath, sample.Rotation, request.Format, request.Quality);
        if (!measurements.Ratios.TryGetValue(key, out var ratio))
        {
            var encoded = await images.MeasureAsync(sample, request.Format, request.Quality, cancellationToken);
            ratio = (double)encoded / Math.Max(1, new FileInfo(sample.ImagePath).Length);
            measurements.Ratios[key] = ratio;
        }
        return (long)(scanned * ratio) + perPage * pages.Count;
    }
}

/// <summary>The measured size ratios, kept for the whole session (see <see cref="EstimateSizeHandler"/>).</summary>
internal sealed class SizeMeasurements
{
    /// <summary>Encoded size divided by scanned size, per page image, rotation, format and quality.</summary>
    public ConcurrentDictionary<(string Image, int Rotation, DocumentFormat Format, ImageQuality Quality), double> Ratios { get; } = new();
}
