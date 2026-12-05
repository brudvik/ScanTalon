using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;
using ScanTalon.Application.Abstractions;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>
/// Analyses and straightens scanned pages with Windows' own codecs and the detectors in this folder:
/// <see cref="BlankPageDetector"/>, <see cref="SkewDetector"/> and <see cref="ImageRotator"/>.
/// </summary>
/// <remarks>The pixel work runs on the thread pool so the UI stays responsive.</remarks>
internal sealed class WindowsPageImageProcessor : IPageImageProcessor
{
    /// <summary>About 100 dpi for an A4/Letter page: enough detail for ink and lines, fast to analyse.</summary>
    internal const int AnalysisWidth = 850;

    /// <summary>
    /// Decides whether the page is blank and, if not, how far its content is skewed, on a copy scaled
    /// down to <see cref="AnalysisWidth"/>.
    /// </summary>
    /// <param name="imagePath">The scanned image.</param>
    /// <param name="cancellationToken">Cancels decoding and analysis.</param>
    /// <returns>The result; the skew is 0 for blank pages, which have no lines to measure.</returns>
    public async Task<ImageAnalysis> AnalyzeAsync(string imagePath, CancellationToken cancellationToken)
    {
        var gray = await WindowsImageCodec.LoadGrayAsync(imagePath, AnalysisWidth, cancellationToken);
        return await Task.Run(() =>
        {
            var blank = BlankPageDetector.IsBlank(gray);
            return new ImageAnalysis(blank, blank ? 0 : SkewDetector.Detect(gray));
        }, cancellationToken);
    }

    /// <summary>Writes a copy of the image turned clockwise by <paramref name="degrees"/>, same size, with white corners.</summary>
    /// <param name="sourcePath">The image to turn; left unchanged.</param>
    /// <param name="targetPath">Where to write the turned JPEG.</param>
    /// <param name="degrees">Clockwise angle; pass the negative of the detected skew to straighten a page.</param>
    /// <param name="resolution">The scan resolution in dpi, written into the JPEG.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <remarks>Works at full resolution: the result replaces the scan, so no detail may be lost.</remarks>
    public async Task RotateAsync(string sourcePath, string targetPath, double degrees, int resolution, CancellationToken cancellationToken)
    {
        var image = await WindowsImageCodec.LoadBgraAsync(sourcePath, maxWidth: null, cancellationToken);
        var rotated = await Task.Run(() => ImageRotator.Rotate(image.Pixels, image.Width, image.Height, degrees), cancellationToken);
        await WindowsImageCodec.SaveJpegAsync(image with { Pixels = rotated }, resolution, targetPath, cancellationToken);
    }

    /// <inheritdoc />
    public async Task CleanAsync(string sourcePath, string targetPath, CleanupMode mode, int resolution, CancellationToken cancellationToken)
    {
        var image = await WindowsImageCodec.LoadBgraAsync(sourcePath, maxWidth: null, cancellationToken);
        await Task.Run(() =>
        {
            if (mode == CleanupMode.BlackAndWhite) ImageCleaner.BlackAndWhite(image.Pixels, image.Width, image.Height, resolution);
            else
            {
                // Shadow first (a spine, a fold, uneven light), so the paper is even before its level is set.
                ShadowLifter.Lift(image.Pixels, image.Width, image.Height);
                ImageCleaner.WhitenPaper(image.Pixels);
            }
        }, cancellationToken);
        await WindowsImageCodec.SaveJpegAsync(image, resolution, targetPath, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>The edges are rounded to whole pixels, so the cut is a plain copy without resampling.</remarks>
    public async Task CropAsync(string sourcePath, string targetPath, PageArea area, int resolution, CancellationToken cancellationToken)
    {
        var image = await WindowsImageCodec.LoadBgraAsync(sourcePath, maxWidth: null, cancellationToken);
        var cut = await Task.Run(() => ImageCropper.Crop(image.Pixels, image.Width, image.Height, area), cancellationToken);
        await WindowsImageCodec.SaveJpegAsync(new WindowsImageCodec.Bgra(cut.Pixels, cut.Width, cut.Height), resolution, targetPath, cancellationToken);
    }

    /// <inheritdoc />
    public async Task EraseAsync(string sourcePath, string targetPath, PageArea area, int resolution, CancellationToken cancellationToken)
    {
        var image = await WindowsImageCodec.LoadBgraAsync(sourcePath, maxWidth: null, cancellationToken);
        await Task.Run(() => ImageEraser.Erase(image.Pixels, image.Width, image.Height, area), cancellationToken);
        await WindowsImageCodec.SaveJpegAsync(image, resolution, targetPath, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<int> RemovePunchHolesAsync(string sourcePath, string targetPath, int resolution, CancellationToken cancellationToken)
    {
        var image = await WindowsImageCodec.LoadBgraAsync(sourcePath, maxWidth: null, cancellationToken);
        var holes = await Task.Run(() => PunchHoles.Remove(image.Pixels, image.Width, image.Height, resolution), cancellationToken);
        if (holes > 0) await WindowsImageCodec.SaveJpegAsync(image, resolution, targetPath, cancellationToken);
        return holes;
    }
}
