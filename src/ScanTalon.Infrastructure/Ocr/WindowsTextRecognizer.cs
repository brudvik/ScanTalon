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
internal sealed class WindowsTextRecognizer : ITextRecognizer
{
    /// <summary>OCR is most reliable around 300 dpi; larger scans are scaled down to this (A4 at 300 dpi is ~3500 px).</summary>
    private const int MaxSide = 4200;

    private readonly ConcurrentDictionary<string, OcrEngine> _engines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lazy<IReadOnlyList<OcrLanguage>> _languages = new(() =>
        OcrEngine.AvailableRecognizerLanguages
            .Select(l => new OcrLanguage(l.LanguageTag, Capitalize(l.NativeName)))
            .OrderBy(l => l.Name, StringComparer.CurrentCulture)
            .ToList());

    public IReadOnlyList<OcrLanguage> Languages => _languages.Value;

    public OcrLanguage? DefaultLanguage =>
        Languages.FirstOrDefault(l => l.Tag.StartsWith("nb", StringComparison.OrdinalIgnoreCase))
        ?? Languages.FirstOrDefault(l => l.Tag.StartsWith("no", StringComparison.OrdinalIgnoreCase))
        ?? Languages.FirstOrDefault(l => l.Tag == OcrEngine.TryCreateFromUserProfileLanguages()?.RecognizerLanguage.LanguageTag)
        ?? Languages.FirstOrDefault();

    public async Task<RecognizedText> RecognizeAsync(string imagePath, int rotation, string languageTag, CancellationToken cancellationToken)
    {
        var engine = _engines.GetOrAdd(languageTag, tag =>
            OcrEngine.TryCreateFromLanguage(new Language(tag))
            ?? throw new DomainException($"Tekstgjenkjenning for «{tag}» er ikke installert i Windows."));

        var (bitmap, scale) = await WindowsImageCodec.LoadForOcrAsync(imagePath, rotation, MaxSide, cancellationToken);
        using (bitmap)
        {
            var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken);

            // Back to the coordinates of the full-size page as shown.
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

    private static string Capitalize(string name) =>
        name.Length == 0 ? name : char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..];
}
