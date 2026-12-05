using System.Collections.Concurrent;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Documents;

/// <summary>
/// Recognizes the text on pages and remembers the result, so a page is read once even when its text is
/// needed twice: for the file name suggested before saving, and for the searchable PDF itself.
/// </summary>
/// <remarks>
/// <para>
/// The cache key is the image file, the rotation and the language. A page whose image changes
/// (straightened) gets a new file name, and a turned page a new rotation, so a stale result is never
/// returned; old entries are simply not asked for again. The text of a page is a few kilobytes, so
/// keeping it for the whole session costs little.
/// </para>
/// <para>
/// Pages are read one at a time. The text is read in the background while scanning (see
/// <see cref="Commands.ReadTextAheadCommand"/>), and a search or a save may ask for the same page at the
/// same moment: the second caller waits and then takes the result from the cache instead of reading the
/// page twice, and the computer is not swamped by several recognitions at once.
/// </para>
/// </remarks>
internal sealed class PageTextReader(ITextRecognizer recognizer, ILogger<PageTextReader> logger)
{
    private readonly ConcurrentDictionary<(string Image, int Rotation, string Language), RecognizedText> _cache = new();

    /// <summary>Lets one recognition run at a time.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>True when the text of <paramref name="page"/> in <paramref name="language"/> is read already.</summary>
    public bool IsRead(ScannedPage page, string language) => _cache.ContainsKey((page.ImagePath, page.Rotation, language));

    /// <summary>The text on <paramref name="page"/>, from the cache or recognized now.</summary>
    /// <param name="page">The page to read.</param>
    /// <param name="language">The OCR language tag.</param>
    /// <param name="cancellationToken">Cancels the recognition.</param>
    /// <returns>The text, or null when this page could not be read (the failure is logged).</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.OcrLanguageMissing"/> when the language is not installed: that would fail for
    /// every page, so it is passed on to the user instead of being swallowed per page.
    /// </exception>
    public async Task<RecognizedText?> ReadAsync(ScannedPage page, string language, CancellationToken cancellationToken)
    {
        var key = (page.ImagePath, page.Rotation, language);
        if (_cache.TryGetValue(key, out var cached)) return cached;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Read meanwhile by the caller that held the gate.
            if (_cache.TryGetValue(key, out cached)) return cached;
            var text = await recognizer.RecognizeAsync(page.ImagePath, page.Rotation, language, cancellationToken);
            _cache[key] = text;
            return text;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not DomainException)
        {
            // One unreadable page should not stop the whole save; it just is not searchable.
            logger.LogWarning(ex, "Text recognition failed for {Image}", page.ImagePath);
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }
}
