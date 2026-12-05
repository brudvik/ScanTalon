using ScanTalon.Application.Abstractions;
using ScanTalon.Infrastructure.Imaging;
using ScanTalon.Infrastructure.Ocr;
using Xunit.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Flattening with the real Windows OCR: the test page is bent like a book page, read, flattened and read
/// again. Needs an OCR language pack in Windows, as <see cref="OcrAndPdfTests"/> does.
/// </summary>
public class PageFlattenerOcrTests(ITestOutputHelper output)
{
    private readonly WindowsTextRecognizer _recognizer = new();

    private string Language => (_recognizer.Languages.FirstOrDefault(l => l.Tag.StartsWith("nb")) ?? _recognizer.DefaultLanguage)?.Tag
                               ?? throw new InvalidOperationException("No OCR language is installed in Windows.");

    [Fact]
    public async Task A_bent_page_is_read_with_straight_lines_after_flattening()
    {
        var bent = Path.Combine(Path.GetTempPath(), $"scantalon-bent-{Guid.NewGuid():N}.jpg");
        var flat = Path.Combine(Path.GetTempPath(), $"scantalon-flat-{Guid.NewGuid():N}.jpg");
        try
        {
            // Bend the test page: each column sinks by up to 40 pixels towards the middle, as a page sags to the spine.
            var page = await WindowsImageCodec.LoadBgraAsync(ImagingTests.Page("text.jpg"), null, CancellationToken.None);
            var pixels = new byte[page.Pixels.Length];
            Parallel.For(0, page.Height, y =>
            {
                for (var x = 0; x < page.Width; x++)
                {
                    var u = (x - page.Width / 2.0) / (page.Width / 2.0);
                    ImageRotator.Sample(page.Pixels, page.Width, page.Height, x, y - 40 * (1 - u * u), pixels, (y * page.Width + x) * 4);
                }
            });
            await WindowsImageCodec.SaveJpegAsync(page with { Pixels = pixels }, 150, bent, CancellationToken.None);

            var before = await _recognizer.RecognizeAsync(bent, 0, Language, CancellationToken.None);
            var outcome = await new WindowsPageFlattener().FlattenAsync(bent, flat, 0, before, 150, CancellationToken.None);
            Assert.Equal(FlattenOutcome.Flattened, outcome);

            var after = await _recognizer.RecognizeAsync(flat, 0, Language, CancellationToken.None);
            var bendBefore = TextCurves.Bend(TextCurves.Find(before.Words, 1, before.ImageWidth));
            var bendAfter = TextCurves.Bend(TextCurves.Find(after.Words, 1, after.ImageWidth));
            output.WriteLine($"Bend before {bendBefore:0.00}, after {bendAfter:0.00} (letter heights)");
            Assert.True(bendAfter < WindowsPageFlattener.MinBend, $"Still bent: {bendAfter:0.00}");

            // Level too, not only without a bow: the ends of each line at the same height, within a fifth of a letter.
            var curves = TextCurves.Find(after.Words, 1, after.ImageWidth);
            var tilt = curves.Select(c => Math.Abs(c.At(c.MaxX) - c.At(c.MinX)) / c.Height).Order().ElementAt(curves.Count / 2);
            output.WriteLine($"Tilt after {tilt:0.00} (letter heights)");
            Assert.True(tilt < 0.2, $"Still tilted: {tilt:0.00}");
            Assert.Contains("Fakturanummer", string.Join(" ", after.Words.Select(w => w.Text)));
        }
        finally
        {
            File.Delete(bent);
            File.Delete(flat);
        }
    }
}
