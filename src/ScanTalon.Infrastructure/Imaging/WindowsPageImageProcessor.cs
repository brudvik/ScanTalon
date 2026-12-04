using ScanTalon.Application.Abstractions;

namespace ScanTalon.Infrastructure.Imaging;

internal sealed class WindowsPageImageProcessor : IPageImageProcessor
{
    /// <summary>About 100 dpi for an A4/Letter page: enough detail for ink and lines, fast to analyse.</summary>
    internal const int AnalysisWidth = 850;

    public async Task<ImageAnalysis> AnalyzeAsync(string imagePath, CancellationToken cancellationToken)
    {
        var gray = await WindowsImageCodec.LoadGrayAsync(imagePath, AnalysisWidth, cancellationToken);
        return await Task.Run(() =>
        {
            var blank = BlankPageDetector.IsBlank(gray);
            return new ImageAnalysis(blank, blank ? 0 : SkewDetector.Detect(gray));
        }, cancellationToken);
    }

    public async Task RotateAsync(string sourcePath, string targetPath, double degrees, int resolution, CancellationToken cancellationToken)
    {
        var image = await WindowsImageCodec.LoadBgraAsync(sourcePath, maxWidth: null, cancellationToken);
        var rotated = await Task.Run(() => ImageRotator.Rotate(image.Pixels, image.Width, image.Height, degrees), cancellationToken);
        await WindowsImageCodec.SaveJpegAsync(image with { Pixels = rotated }, resolution, targetPath, cancellationToken);
    }
}
