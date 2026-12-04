using System.Collections.Concurrent;
using System.Globalization;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Infrastructure.Imaging;
using Windows.Globalization;
using Windows.Media.Ocr;

namespace ScanTalon.Infrastructure.Ocr;

/// <summary>
/// Text recognition with Windows' built-in OCR (Windows.Media.Ocr): offline and free, uses the
/// language packs installed in Windows (Settings → Time &amp; language → Language → Optional features).
/// </summary>
/// <remarks>
/// The words come back with pixel coordinates on the page as shown (after its rotation), at full size,
/// which is what the PDF exporter needs to lay an invisible text layer over the image.
/// </remarks>
internal sealed class WindowsTextRecognizer : ITextRecognizer
{
    /// <summary>
    /// The largest side, in pixels, handed to the OCR engine. OCR is most reliable around 300 dpi (A4 at 300 dpi is
    /// ~3500 px); larger scans are scaled down to this, and the word coordinates scaled back up.
    /// </summary>
    private const int MaxSide = 4200;

    /// <summary>
    /// OCR engines per language tag. Creating an engine loads the language model, so each is created once and reused.
    /// </summary>
    private readonly ConcurrentDictionary<string, OcrEngine> _engines = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The installed OCR languages, read once per app run: enumerating them is not free and the list rarely changes.</summary>
    private readonly Lazy<IReadOnlyList<OcrLanguage>> _languages = new(() =>
        OcrEngine.AvailableRecognizerLanguages
            // NativeName is lower case for some languages (Norwegian, for example); capitalise it for the list.
            .Select(l => new OcrLanguage(l.LanguageTag, Capitalize(l.NativeName)))
            .OrderBy(l => l.Name, StringComparer.CurrentCulture)
            .ToList());

    /// <summary>The preselected language, worked out once per app run (see <see cref="DefaultLanguage"/>).</summary>
    private readonly Lazy<OcrLanguage?> _defaultLanguage;

    /// <summary>Creates the recognizer; nothing is loaded until the languages are first asked for.</summary>
    public WindowsTextRecognizer()
    {
        _defaultLanguage = new Lazy<OcrLanguage?>(FindDefaultLanguage);
    }

    /// <summary>The OCR languages installed in Windows, by their native names in alphabetical order.</summary>
    public IReadOnlyList<OcrLanguage> Languages => _languages.Value;

    /// <summary>
    /// Norwegian Bokmal ("nb") when installed, then any other Norwegian ("no"), then the language Windows
    /// picks from the user's profile, then the first installed language; null when none is installed.
    /// </summary>
    public OcrLanguage? DefaultLanguage => _defaultLanguage.Value;

    /// <summary>Picks the default language; see <see cref="DefaultLanguage"/> for the order.</summary>
    private OcrLanguage? FindDefaultLanguage()
    {
        var norwegian = Languages.FirstOrDefault(l => l.Tag.StartsWith("nb", StringComparison.OrdinalIgnoreCase))
                        ?? Languages.FirstOrDefault(l => l.Tag.StartsWith("no", StringComparison.OrdinalIgnoreCase));
        if (norwegian is not null) return norwegian;

        // Asking Windows for the profile language creates an engine, which loads a language model.
        // Do it once and reuse the engine for recognition, instead of creating one per listed language.
        var profile = OcrEngine.TryCreateFromUserProfileLanguages();
        if (profile is null) return Languages.FirstOrDefault();

        var tag = profile.RecognizerLanguage.LanguageTag;
        _engines.TryAdd(tag, profile);
        return Languages.FirstOrDefault(l => string.Equals(l.Tag, tag, StringComparison.OrdinalIgnoreCase))
               ?? Languages.FirstOrDefault();
    }

    /// <summary>Recognizes the words on a page, read upright as the page is shown.</summary>
    /// <param name="imagePath">The scanned image.</param>
    /// <param name="rotation">The page's rotation (0/90/180/270); text is read on the page as shown.</param>
    /// <param name="languageTag">The BCP-47 tag of an installed OCR language, e.g. "nb-NO".</param>
    /// <param name="cancellationToken">Cancels decoding and recognition.</param>
    /// <returns>
    /// The words with bounding boxes in full-size pixels of the rotated page, and that page's size.
    /// </returns>
    /// <exception cref="DomainException"><see cref="ErrorCode.OcrLanguageMissing"/> when the language pack is not installed.</exception>
    public async Task<RecognizedText> RecognizeAsync(string imagePath, int rotation, string languageTag, CancellationToken cancellationToken)
    {
        // A failed creation throws out of GetOrAdd and is not cached, so installing the language later works.
        var engine = _engines.GetOrAdd(languageTag, tag =>
            OcrEngine.TryCreateFromLanguage(new Language(tag))
            ?? throw new DomainException(ErrorCode.OcrLanguageMissing, tag));

        var (bitmap, scale) = await WindowsImageCodec.LoadForOcrAsync(imagePath, rotation, MaxSide, cancellationToken);
        using (bitmap)
        {
            var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken);

            // Back to the coordinates of the full-size page as shown: the bitmap may have been scaled down.
            var words = result.Lines
                .SelectMany(line => line.Words)
                .Select(w => new RecognizedWord(
                    w.Text,
                    w.BoundingRect.X / scale,
                    w.BoundingRect.Y / scale,
                    w.BoundingRect.Width / scale,
                    w.BoundingRect.Height / scale))
                .ToList();

            return new RecognizedText(
                (int)Math.Round(bitmap.PixelWidth / scale),
                (int)Math.Round(bitmap.PixelHeight / scale),
                words);
        }
    }

    /// <summary>Upper-cases the first letter, using the current culture's casing rules.</summary>
    private static string Capitalize(string name) =>
        name.Length == 0 ? name : char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..];
}
