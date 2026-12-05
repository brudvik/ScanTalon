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

            // Windows gives the boxes as if the text were level: on a page whose text leans by TextAngle, they are
            // turned back by that angle around the centre, so they lie where the words are in the image. Then back
            // to the coordinates of the full-size page as shown: the bitmap may have been scaled down.
            var level = new Leveled(result.TextAngle ?? 0, bitmap.PixelWidth / 2.0, bitmap.PixelHeight / 2.0);
            var words = result.Lines
                .SelectMany(line => line.Words)
                .Select(w =>
                {
                    var (x, y) = level.ToImage(w.BoundingRect.X + w.BoundingRect.Width / 2, w.BoundingRect.Y + w.BoundingRect.Height / 2);
                    return new RecognizedWord(
                        w.Text,
                        (x - w.BoundingRect.Width / 2) / scale,
                        (y - w.BoundingRect.Height / 2) / scale,
                        w.BoundingRect.Width / scale,
                        w.BoundingRect.Height / scale);
                })
                .ToList();

            return new RecognizedText(
                (int)Math.Round(bitmap.PixelWidth / scale),
                (int)Math.Round(bitmap.PixelHeight / scale),
                words);
        }
    }

    /// <summary>The largest side used to find the reading direction: enough to read body text, and quick.</summary>
    private const int OrientationSide = 1600;

    /// <summary>Fewer well-formed words than this, and the page is left as it is: too little text to judge.</summary>
    private const int MinWords = 6;

    /// <inheritdoc />
    /// <remarks>
    /// The page is read the way it is shown and turned half a turn; only when neither gives text are the
    /// quarter turns tried. Text read the wrong way round comes out as few words, mostly not words at all,
    /// so the direction with clearly the most real words wins. It must beat the others by half again,
    /// or the page is left alone: turning a page wrongly is worse than not turning it.
    /// </remarks>
    public async Task<int> FindUprightTurnAsync(string imagePath, int rotation, string languageTag, CancellationToken cancellationToken)
    {
        var engine = _engines.GetOrAdd(languageTag, tag =>
            OcrEngine.TryCreateFromLanguage(new Language(tag))
            ?? throw new DomainException(ErrorCode.OcrLanguageMissing, tag));

        var scores = new Dictionary<int, int>();
        foreach (var turn in new[] { 0, 180 })
            scores[turn] = await ScoreAsync(engine, imagePath, (rotation + turn) % 360, cancellationToken);
        if (scores.Values.Max() < MinWords)
            foreach (var turn in new[] { 90, 270 })
                scores[turn] = await ScoreAsync(engine, imagePath, (rotation + turn) % 360, cancellationToken);

        var ranked = scores.OrderByDescending(s => s.Value).ToList();
        var best = ranked[0];
        return best.Value >= MinWords && best.Value >= ranked[1].Value * 1.5 ? best.Key : 0;
    }

    /// <summary>The number of real-looking words (three or more letters, nothing else) read at <paramref name="rotation"/>.</summary>
    private static async Task<int> ScoreAsync(OcrEngine engine, string imagePath, int rotation, CancellationToken cancellationToken)
    {
        var (bitmap, _) = await WindowsImageCodec.LoadForOcrAsync(imagePath, rotation, OrientationSide, cancellationToken);
        using (bitmap)
        {
            var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken);
            return result.Lines.SelectMany(l => l.Words).Count(w => w.Text.Length >= 3 && w.Text.All(char.IsLetter));
        }
    }

    /// <summary>Upper-cases the first letter, using the current culture's casing rules.</summary>
    private static string Capitalize(string name) =>
        name.Length == 0 ? name : char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..];

    /// <summary>
    /// Turns a point from the level frame Windows reports word boxes in back into the image: clockwise by the
    /// text's angle, around the image's centre.
    /// </summary>
    /// <param name="Degrees">The text's clockwise angle (OcrResult.TextAngle).</param>
    /// <param name="CenterX">The image's centre, horizontally.</param>
    /// <param name="CenterY">The image's centre, vertically.</param>
    internal readonly record struct Leveled(double Degrees, double CenterX, double CenterY)
    {
        /// <summary>The point in the image.</summary>
        public (double X, double Y) ToImage(double x, double y)
        {
            if (Degrees == 0) return (x, y);
            var radians = Degrees * Math.PI / 180;
            var (dx, dy) = (x - CenterX, y - CenterY);
            return (CenterX + dx * Math.Cos(radians) - dy * Math.Sin(radians), CenterY + dx * Math.Sin(radians) + dy * Math.Cos(radians));
        }
    }
}
