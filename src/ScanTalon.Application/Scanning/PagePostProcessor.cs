using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents;
using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Scanning;

/// <summary>Blank-page check and straightening, shared by the scan commands and the straighten command.</summary>
/// <remarks>
/// <para>
/// The pixel work is done by <see cref="IPageImageProcessor"/>: it detects blank pages and measures
/// the skew from a projection profile of the content. This class decides what to do with the result.
/// </para>
/// <para>
/// The slow pixel work runs without <see cref="IDocumentSession.Lock"/>, so the user can keep working;
/// only the switch to the new image file is done under the lock, so a page that is already in the
/// document (the straighten command) never shows a half-replaced state to other readers.
/// </para>
/// </remarks>
internal sealed class PagePostProcessor(
    IPageImageProcessor images,
    IPageStore store,
    IDocumentSession session,
    DocumentHistory history,
    ITextRecognizer recognizer,
    ILogger<PagePostProcessor> logger)
{
    /// <summary>Analyses the page's image for blankness and skew.</summary>
    /// <param name="page">The page whose image is analysed.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>Whether the page is blank and how skewed it is.</returns>
    public Task<ImageAnalysis> AnalyzeAsync(ScannedPage page, CancellationToken cancellationToken) =>
        images.AnalyzeAsync(page.ImagePath, cancellationToken);

    /// <summary>Straightens the page when it is worth it.</summary>
    /// <param name="page">The page; its image is replaced by a rotated copy and the old file is deleted.</param>
    /// <param name="analysis">The page's analysis from <see cref="AnalyzeAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the rotation; the page then keeps its old image.</param>
    /// <returns>The angle the page was turned by, or 0 when it was left alone.</returns>
    /// <remarks>
    /// Blank pages are never rotated: their measured angle is noise. The angle must also lie within
    /// <see cref="ScanOptions.WorthStraightening"/>'s limits.
    /// </remarks>
    public async Task<double> StraightenAsync(ScannedPage page, ImageAnalysis analysis, CancellationToken cancellationToken)
    {
        if (analysis.IsBlank || !ScanOptions.WorthStraightening(analysis.SkewDegrees)) return 0;

        // Write the rotated copy to a new file instead of overwriting: the old image may still be
        // shown (and locked) by the UI, and the page only switches over once the copy is complete.
        var target = store.NewPath();
        try
        {
            await images.RotateAsync(page.ImagePath, target, -analysis.SkewDegrees, page.Resolution, cancellationToken);
        }
        catch
        {
            // Cancelled or failed: the page keeps its old image, and the unfinished copy must not pile up.
            store.Delete(target);
            throw;
        }

        string old;
        lock (session.Lock) old = page.ReplaceImage(target);
        history.Release(old); // kept while an undo state still shows the crooked page
        logger.LogInformation("Page straightened by {Degrees:0.00}°", -analysis.SkewDegrees);
        return -analysis.SkewDegrees;
    }

    /// <summary>Applies <paramref name="options"/> to a page that just came from the scanner.</summary>
    /// <param name="page">The new page, not yet in the document.</param>
    /// <param name="options">Whether to remove blank pages, to straighten and to turn upright.</param>
    /// <param name="allowRemove">False for the glass: a page put there is always wanted. Also false for duplex passes, whose blank pages are removed only after merging.</param>
    /// <param name="cancellationToken">Cancels the analysis or rotation.</param>
    /// <returns>
    /// What happened; when <see cref="PostProcessResult.Removed"/> the page's image is already deleted.
    /// A page turned upright counts as straightened.
    /// </returns>
    public async Task<PostProcessResult> ProcessAsync(ScannedPage page, ScanOptions options, bool allowRemove, CancellationToken cancellationToken)
    {
        // Skip the (slow) analysis entirely when nothing would use it.
        if (!options.Straighten && !(options.RemoveBlankPages && allowRemove))
            return new PostProcessResult(false, await TurnUprightAsync(page, options.UprightLanguage, cancellationToken));

        var analysis = await AnalyzeAsync(page, cancellationToken);
        if (analysis.IsBlank && options.RemoveBlankPages && allowRemove)
        {
            store.Delete(page.ImagePath);
            return new PostProcessResult(Removed: true, Straightened: false);
        }

        var straightened = options.Straighten && await StraightenAsync(page, analysis, cancellationToken) != 0;
        // A blank page has no text to read the direction from.
        var turned = !analysis.IsBlank && await TurnUprightAsync(page, options.UprightLanguage, cancellationToken);
        return new PostProcessResult(Removed: false, straightened || turned);
    }

    /// <summary>Turns the page by quarter turns so its text reads upright; lossless, only the rotation changes.</summary>
    /// <param name="page">The page; under the lock when it is already in the document.</param>
    /// <param name="language">The OCR language to read with; null does nothing.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>True when the page was turned.</returns>
    public async Task<bool> TurnUprightAsync(ScannedPage page, string? language, CancellationToken cancellationToken)
    {
        if (language is null) return false;
        int rotation;
        lock (session.Lock) rotation = page.Rotation;
        var turn = await recognizer.FindUprightTurnAsync(page.ImagePath, rotation, language, cancellationToken);
        if (turn == 0) return false;
        lock (session.Lock) page.Rotate(turn);
        logger.LogInformation("Page turned {Degrees}° to read upright", turn);
        return true;
    }
}

/// <summary>What <see cref="PagePostProcessor.ProcessAsync"/> did to a page.</summary>
/// <param name="Removed">The page was blank and removed; its image is deleted and it must not be added to the document.</param>
/// <param name="Straightened">The page's image was replaced by a straightened copy.</param>
internal sealed record PostProcessResult(bool Removed, bool Straightened)
{
    /// <summary>Nothing was done to the page.</summary>
    public static PostProcessResult Unchanged { get; } = new(false, false);
}
