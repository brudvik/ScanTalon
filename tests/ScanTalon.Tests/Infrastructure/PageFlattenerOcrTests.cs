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

    [Fact]
    public async Task At_the_spine_the_squeezed_text_is_widened_and_the_shadow_lifted()
    {
        var bent = Path.Combine(Path.GetTempPath(), $"scantalon-gutter-{Guid.NewGuid():N}.jpg");
        var flat = Path.Combine(Path.GetTempPath(), $"scantalon-gutter-flat-{Guid.NewGuid():N}.jpg");
        try
        {
            // A right-hand page with its spine on the left: in the third nearest the spine the page lifts off the
            // glass, so the lines bend away from the middle of the page, the text is squeezed and it darkens.
            var page = await WindowsImageCodec.LoadBgraAsync(ImagingTests.Page("text.jpg"), null, CancellationToken.None);
            int w = page.Width, h = page.Height;
            double edge = 0.35 * w, cy = h / 2.0;
            var pixels = new byte[page.Pixels.Length];
            Parallel.For(0, h, y =>
            {
                for (var x = 0; x < w; x++)
                {
                    var t = Math.Max(0, (edge - x) / edge);
                    var xs = x < edge ? edge - (edge - x) * (1 + 0.6 * t * t) : x;
                    var ys = cy + (y - cy) / (1 + 0.06 * t * t);
                    var at = (y * w + x) * 4;
                    ImageRotator.Sample(page.Pixels, w, h, xs, ys, pixels, at);
                    for (var c = 0; c < 3; c++) pixels[at + c] = (byte)(pixels[at + c] * (1 - 0.5 * t * t));
                }
            });
            await WindowsImageCodec.SaveJpegAsync(page with { Pixels = pixels }, 150, bent, CancellationToken.None);

            var before = await _recognizer.RecognizeAsync(bent, 0, Language, CancellationToken.None);
            Assert.Equal(FlattenOutcome.Flattened, await new WindowsPageFlattener().FlattenAsync(bent, flat, 0, before, 150, CancellationToken.None));
            var after = await _recognizer.RecognizeAsync(flat, 0, Language, CancellationToken.None);
            var original = await _recognizer.RecognizeAsync(ImagingTests.Page("text.jpg"), 0, Language, CancellationToken.None);

            // Letter width near the spine (the first words of the lines) against the original page.
            static double Letters(RecognizedText t) => t.Words.Where(x => x.Text.Count(char.IsLetter) >= 4 && x.X < 0.3 * t.ImageWidth)
                .Select(x => x.Width / x.Text.Length).Order().ElementAt(t.Words.Count(x => x.Text.Count(char.IsLetter) >= 4 && x.X < 0.3 * t.ImageWidth) / 2);
            output.WriteLine($"Letter width at the spine: original {Letters(original):0.0}, bent {Letters(before):0.0}, flattened {Letters(after):0.0}");
            Assert.InRange(Letters(after) / Letters(original), 0.9, 1.12);

            // The paper near the spine is about as light as in the middle again.
            var image = await WindowsImageCodec.LoadBgraAsync(flat, null, CancellationToken.None);
            int Paper(double from, double to)
            {
                var v = new List<int>();
                for (var y = h / 4; y < h * 3 / 4; y += 4)
                for (var x = (int)(from * w); x < (int)(to * w); x += 4) v.Add(image.Pixels[(y * w + x) * 4 + 1]);
                v.Sort();
                return v[(int)(v.Count * 0.9)];
            }
            output.WriteLine($"Paper at the spine {Paper(0.02, 0.12)}, in the middle {Paper(0.45, 0.6)}");
            Assert.True(Paper(0.02, 0.12) >= Paper(0.45, 0.6) - 15);
        }
        finally
        {
            File.Delete(bent);
            File.Delete(flat);
        }
    }
}
