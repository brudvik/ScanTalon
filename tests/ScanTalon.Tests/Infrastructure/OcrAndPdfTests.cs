using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Ocr;
using ScanTalon.Infrastructure.Pdf;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>Windows OCR and the searchable PDF. Needs the Norwegian (or English) OCR language pack in Windows.</summary>
public class OcrAndPdfTests(ITestOutputHelper output)
{
    private readonly WindowsTextRecognizer _recognizer = new();

    private string Language => (_recognizer.Languages.FirstOrDefault(l => l.Tag.StartsWith("nb")) ?? _recognizer.DefaultLanguage)?.Tag
                               ?? throw new InvalidOperationException("Ingen OCR-språk installert i Windows.");

    [Fact]
    public void Norwegian_is_preferred_when_installed()
    {
        output.WriteLine(string.Join(", ", _recognizer.Languages.Select(l => $"{l.Tag} ({l.Name})")));
        if (_recognizer.Languages.Any(l => l.Tag.StartsWith("nb")))
            Assert.StartsWith("nb", _recognizer.DefaultLanguage!.Tag);
    }

    [Fact]
    public async Task Reads_the_text_of_a_page_with_positions()
    {
        var text = await _recognizer.RecognizeAsync(ImagingTests.Page("text.jpg"), 0, Language, CancellationToken.None);
        var all = string.Join(" ", text.Words.Select(w => w.Text));
        output.WriteLine(all);

        Assert.Equal(1240, text.ImageWidth);
        Assert.Equal(1754, text.ImageHeight);
        Assert.Contains("Fakturanummer", all);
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

        Assert.Equal(1754, text.ImageWidth);
        Assert.Equal(1240, text.ImageHeight);
    }

    [Fact]
    public async Task Searchable_pdf_has_the_words_where_they_are_in_the_image()
    {
        var page = new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 150);
        var text = await _recognizer.RecognizeAsync(page.ImagePath, 0, Language, CancellationToken.None);
        var path = Path.Combine(Path.GetTempPath(), $"scantalon-test-{Guid.NewGuid():N}.pdf");
        try
        {
            await new PdfSharpExporter().ExportAsync([new ExportPage(page, text)], path, CancellationToken.None);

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
            await new PdfSharpExporter().ExportAsync([new ExportPage(page, null)], path, CancellationToken.None);

            using var pdf = PdfDocument.Open(path);
            Assert.Empty(pdf.GetPage(1).GetWords());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
