using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Scanning;

/// <summary>Blank-page check and straightening, shared by the scan commands and the straighten command.</summary>
internal sealed class PagePostProcessor(IPageImageProcessor images, IPageStore store, ILogger<PagePostProcessor> logger)
{
    public Task<ImageAnalysis> AnalyzeAsync(ScannedPage page, CancellationToken cancellationToken) =>
        images.AnalyzeAsync(page.ImagePath, cancellationToken);

    /// <summary>Straightens the page when it is worth it.</summary>
    /// <returns>The angle the page was turned by, or 0 when it was left alone.</returns>
    public async Task<double> StraightenAsync(ScannedPage page, ImageAnalysis analysis, CancellationToken cancellationToken)
    {
        if (analysis.IsBlank || !ScanOptions.WorthStraightening(analysis.SkewDegrees)) return 0;

        var target = store.NewPath();
        await images.RotateAsync(page.ImagePath, target, -analysis.SkewDegrees, page.Resolution, cancellationToken);
        store.Delete(page.ReplaceImage(target));
        logger.LogInformation("Side rettet opp {Degrees:0.00}°", -analysis.SkewDegrees);
        return -analysis.SkewDegrees;
    }

    /// <summary>Applies <paramref name="options"/> to a page that just came from the scanner.</summary>
    /// <param name="allowRemove">False for the glass: a page put there is always wanted.</param>
    /// <returns>What happened; when <see cref="PostProcessResult.Removed"/> the page's image is already deleted.</returns>
    public async Task<PostProcessResult> ProcessAsync(ScannedPage page, ScanOptions options, bool allowRemove, CancellationToken cancellationToken)
    {
        if (!options.Straighten && !(options.RemoveBlankPages && allowRemove)) return PostProcessResult.Unchanged;

        var analysis = await AnalyzeAsync(page, cancellationToken);
        if (analysis.IsBlank && options.RemoveBlankPages && allowRemove)
        {
            store.Delete(page.ImagePath);
            return new PostProcessResult(Removed: true, Straightened: false);
        }

        var straightened = options.Straighten && await StraightenAsync(page, analysis, cancellationToken) != 0;
        return new PostProcessResult(Removed: false, straightened);
    }
}

internal sealed record PostProcessResult(bool Removed, bool Straightened)
{
    public static PostProcessResult Unchanged { get; } = new(false, false);
}
