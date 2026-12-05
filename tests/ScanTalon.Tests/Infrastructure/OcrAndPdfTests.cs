using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Ocr;
using ScanTalon.Infrastructure.Pdf;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Windows OCR and the searchable PDF. Needs the Norwegian (or English) OCR language pack in Windows.
/// </summary>
/// <remarks>
/// These are integration tests on purpose: they run the real Windows OCR engine on a synthetic page
/// (tools/make-test-pages.ps1) and read the exported PDF back with PdfPig, to check that the invisible
/// text layer is searchable and lies where the words are in the image.
/// </remarks>
public class OcrAndPdfTests(ITestOutputHelper output)
{
    /// <summary>The recognizer under test; a fresh one per test, as xUnit creates the class per test.</summary>
    private readonly WindowsTextRecognizer _recognizer = new();

    /// <summary>Norwegian Bokmal when installed (the test page is Norwegian), otherwise the recognizer's default.</summary>
    private string Language => (_recognizer.Languages.FirstOrDefault(l => l.Tag.StartsWith("nb")) ?? _recognizer.DefaultLanguage)?.Tag
                               ?? throw new InvalidOperationException("No OCR language is installed in Windows.");

    [Fact]
    public void Norwegian_is_preferred_when_installed()
    {
        output.WriteLine(string.Join(", ", _recognizer.Languages.Select(l => $"{l.Tag} ({l.Name})")));
        // Only meaningful on machines with the Norwegian pack; elsewhere the test passes without asserting.
        if (_recognizer.Languages.Any(l => l.Tag.StartsWith("nb")))
            Assert.StartsWith("nb", _recognizer.DefaultLanguage!.Tag);
    }

    [Fact]
    public async Task Reads_the_text_of_a_page_with_positions()
    {
        var text = await _recognizer.RecognizeAsync(ImagingTests.Page("text.jpg"), 0, Language, CancellationToken.None);
        var all = string.Join(" ", text.Words.Select(w => w.Text));
        output.WriteLine(all);

        // The test page is A4 at 150 dpi; it is below the OCR size cap, so it is read at full size.
        Assert.Equal(1240, text.ImageWidth);
        Assert.Equal(1754, text.ImageHeight);
        Assert.Contains("Fakturanummer", all);
        // A word with the Norwegian letters, to check the language pack and Unicode survive.
        Assert.Contains("Blåbærsyltetøy", all);

        // The heading is drawn at (150, 160) in the test page.
        var heading = text.Words.First(w => w.Text == "Testdokument");
        Assert.InRange(heading.X, 130, 175);
        Assert.InRange(heading.Y, 150, 200);
    }

    [Fact]
    public async Task Coordinates_follow_the_rotation_of_the_page()
    {
        var text = await _recognizer.RecognizeAsync(ImagingTests.Page("text.jpg"), 90, Language, CancellationToken.None);

        // Turned a quarter: the page as shown is landscape, so width and height swap.
        Assert.Equal(1754, text.ImageWidth);
        Assert.Equal(1240, text.ImageHeight);
    }

    [Fact]
    public async Task Word_boxes_on_a_leaning_page_lie_where_the_words_are()
    {
        // Turn the test page 3 degrees clockwise: the heading's words then step down from left to right.
        var page = await ScanTalon.Infrastructure.Imaging.WindowsImageCodec.LoadBgraAsync(ImagingTests.Page("text.jpg"), null, CancellationToken.None);
        var turned = ScanTalon.Infrastructure.Imaging.ImageRotator.Rotate(page.Pixels, page.Width, page.Height, 3);
        var path = Path.Combine(Path.GetTempPath(), $"scantalon-leaning-{Guid.NewGuid():N}.jpg");
        try
        {
            await ScanTalon.Infrastructure.Imaging.WindowsImageCodec.SaveJpegAsync(page with { Pixels = turned }, 150, path, CancellationToken.None);
            var text = await _recognizer.RecognizeAsync(path, 0, Language, CancellationToken.None);

            var first = text.Words.First(w => w.Text == "Testdokument");
            var last = text.Words.First(w => w.Text == "ScanTalon");
            var slope = (last.Y + last.Height / 2 - (first.Y + first.Height / 2)) / (last.X + last.Width / 2 - (first.X + first.Width / 2));
            output.WriteLine($"Slope of the heading: {slope:0.000} (tan 3 degrees = 0.052)");
            Assert.InRange(slope, 0.035, 0.07);

            // The heading starts at (150, 160) on the level page; turned 3 degrees around the centre, near (188, 136).
            Assert.InRange(first.X, 165, 215);
            Assert.InRange(first.Y + first.Height / 2, 115, 175);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Searchable_pdf_has_the_words_where_they_are_in_the_image()
    {
        var page = new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 150);
        var text = await _recognizer.RecognizeAsync(page.ImagePath, 0, Language, CancellationToken.None);
        var path = Path.Combine(Path.GetTempPath(), $"scantalon-test-{Guid.NewGuid():N}.pdf");
        try
        {
            await new PdfSharpExporter().ExportAsync([new ExportPage(page, text)], path, new PdfExportOptions(), CancellationToken.None);

            using var pdf = PdfDocument.Open(path);
            var pdfPage = pdf.GetPage(1);
            var pdfText = string.Join(" ", pdfPage.GetWords().Select(w => w.Text));
            output.WriteLine(pdfText);

            Assert.Contains("Fakturanummer", pdfText);
            Assert.Contains("Blåbærsyltetøy", pdfText);

            // A4 at 150 dpi: 1240 px = 595 pt. The heading starts 150 px = 72 pt from the left edge and
            // 160 px = 77 pt from the top (PDF measures from the bottom: 842 − 77 ≈ 765).
            var heading = pdfPage.GetWords().First(w => w.Text == "Testdokument");
            Assert.InRange(pdfPage.Width, 594, 596);
            Assert.InRange(heading.BoundingBox.Left, 62, 84);
            Assert.InRange(heading.BoundingBox.Top, 740, 775);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Pdf_without_text_has_no_text_layer()
    {
        var page = new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 150);
        var path = Path.Combine(Path.GetTempPath(), $"scantalon-test-{Guid.NewGuid():N}.pdf");
        try
        {
            await new PdfSharpExporter().ExportAsync([new ExportPage(page, null)], path, new PdfExportOptions(), CancellationToken.None);

            // Only the image: PdfPig must find no words at all.
            using var pdf = PdfDocument.Open(path);
            Assert.Empty(pdf.GetPage(1).GetWords());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
