using System.Text;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Imaging;
using ScanTalon.Infrastructure.Pdf;
using UglyToad.PdfPig;
using Windows.Graphics.Imaging;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Saving in the other formats: PDF/A, smaller images, JPEG and PNG files per page, a multi-page TIFF,
/// and adding pages to a PDF that already exists. Uses the synthetic A4 test page at 150 dpi.
/// </summary>
public sealed class ExportFormatTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-export-").FullName;

    private static ScannedPage Page(int rotation = 0, int dpi = 150) => new(Guid.NewGuid(), ImagingTests.Page("text.jpg"), dpi, rotation);

    private string File(string name) => Path.Combine(_folder, name);

    [Fact]
    public async Task Pdf_a_declares_level_1b_and_keeps_the_text_searchable()
    {
        var path = File("archive.pdf");
        var text = new RecognizedText(1240, 1754, [new RecognizedWord("Arkiv", 100, 100, 200, 40)]);

        await new PdfSharpExporter().ExportAsync([new ExportPage(Page(), text)], path, new PdfExportOptions(PdfA: true), CancellationToken.None);

        var raw = Encoding.ASCII.GetString(await System.IO.File.ReadAllBytesAsync(path));
        Assert.Contains("<pdfaid:part>1</pdfaid:part>", raw);
        Assert.Contains("<pdfaid:conformance>B</pdfaid:conformance>", raw);
        Assert.Contains("/OutputIntents", raw);
        using var pdf = PdfDocument.Open(path);
        Assert.Contains("Arkiv", pdf.GetPage(1).Text);
    }

    [Fact]
    public async Task Smaller_qualities_give_smaller_pdfs_of_the_same_page_size()
    {
        async Task<(long Bytes, double Width)> Save(ImageQuality quality)
        {
            var path = File($"{quality}.pdf");
            await new PdfSharpExporter().ExportAsync([new ExportPage(Page(dpi: 300), null)], path, new PdfExportOptions(Quality: quality), CancellationToken.None);
            using var pdf = PdfDocument.Open(path);
            return (new FileInfo(path).Length, pdf.GetPage(1).Width);
        }

        var original = await Save(ImageQuality.Original);
        var balanced = await Save(ImageQuality.Balanced);
        var small = await Save(ImageQuality.Small);

        Assert.True(balanced.Bytes < original.Bytes, $"{balanced.Bytes} < {original.Bytes}");
        Assert.True(small.Bytes < balanced.Bytes, $"{small.Bytes} < {balanced.Bytes}");
        // The physical size stays the same: 1240 px at "300 dpi" is 297.6 points wide in every quality.
        Assert.Equal(original.Width, balanced.Width, 1);
        Assert.Equal(original.Width, small.Width, 1);
    }

    [Fact]
    public async Task Pages_are_added_to_the_end_of_an_existing_pdf()
    {
        var path = File("existing.pdf");
        var exporter = new PdfSharpExporter();
        await exporter.ExportAsync([new ExportPage(Page(), null), new ExportPage(Page(), null)], path, new PdfExportOptions(), CancellationToken.None);

        await exporter.ExportAsync([new ExportPage(Page(90), null)], path, new PdfExportOptions(AppendToExisting: true), CancellationToken.None);

        using var pdf = PdfDocument.Open(path);
        Assert.Equal(3, pdf.NumberOfPages);
        Assert.True(pdf.GetPage(3).Width > pdf.GetPage(3).Height, "the turned page is landscape");
    }

    [Fact]
    public async Task A_damaged_pdf_cannot_be_appended_to()
    {
        var path = File("broken.pdf");
        await System.IO.File.WriteAllTextAsync(path, "not a pdf");

        var error = await Assert.ThrowsAsync<ScanTalon.Domain.DomainException>(() =>
            new PdfSharpExporter().ExportAsync([new ExportPage(Page(), null)], path, new PdfExportOptions(AppendToExisting: true), CancellationToken.None));

        Assert.Equal(ScanTalon.Domain.ErrorCode.PdfCannotBeOpened, error.Code);
        Assert.Equal("not a pdf", await System.IO.File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Jpeg_and_png_write_one_upright_file_per_page_numbered_in_order()
    {
        var exporter = new ImageFileExporter();

        var jpegs = await exporter.ExportAsync([Page(), Page(90)], File("letter.jpg"), DocumentFormat.Jpeg, ImageQuality.Original, CancellationToken.None);
        var png = await exporter.ExportAsync([Page()], File("single.png"), DocumentFormat.Png, ImageQuality.Original, CancellationToken.None);

        Assert.Equal([File("letter-1.jpg"), File("letter-2.jpg")], jpegs);
        Assert.Equal([File("single.png")], png);
        // The first page is the scanner's JPEG untouched; the second is turned upright (landscape).
        Assert.Equal(await System.IO.File.ReadAllBytesAsync(ImagingTests.Page("text.jpg")), await System.IO.File.ReadAllBytesAsync(jpegs[0]));
        var (width, height, _) = await Describe(jpegs[1]);
        Assert.True(width > height);
        Assert.Equal([0x89, (byte)'P'], (await System.IO.File.ReadAllBytesAsync(png[0]))[..2]);
    }

    [Fact]
    public async Task Tiff_holds_every_page_in_one_file()
    {
        var files = await new ImageFileExporter().ExportAsync([Page(), Page(), Page(180)], File("all.tif"), DocumentFormat.Tiff, ImageQuality.Original, CancellationToken.None);

        var (_, _, frames) = await Describe(Assert.Single(files));
        Assert.Equal(3u, frames);
    }

    [Fact]
    public void Many_pages_get_numbers_padded_for_sorting() =>
        Assert.Equal(Path.Combine("C:\\x", "scan-07.jpg"), ImageFileExporter.Numbered(Path.Combine("C:\\x", "scan.jpg"), 7, 12));

    [Fact]
    public async Task Measuring_a_page_follows_the_quality()
    {
        var exporter = new ImageFileExporter();
        var page = Page(dpi: 300);

        var original = await exporter.MeasureAsync(page, DocumentFormat.Pdf, ImageQuality.Original, CancellationToken.None);
        var small = await exporter.MeasureAsync(page, DocumentFormat.Pdf, ImageQuality.Small, CancellationToken.None);

        Assert.Equal(new FileInfo(page.ImagePath).Length, original);
        Assert.True(small < original / 2);
    }

    /// <summary>Width, height (of the first frame) and number of frames of an image file.</summary>
    private static async Task<(uint Width, uint Height, uint Frames)> Describe(string path)
    {
        using var stream = new MemoryStream(await System.IO.File.ReadAllBytesAsync(path)).AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        return (decoder.PixelWidth, decoder.PixelHeight, decoder.FrameCount);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
