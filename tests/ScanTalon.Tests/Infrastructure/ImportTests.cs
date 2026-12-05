using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Imaging;
using ScanTalon.Infrastructure.Pdf;
using Windows.Graphics.Imaging;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Importing files as pages: the pages of a PDF, every frame of a TIFF, transparent pictures on white,
/// and a clear error for files that are not pictures.
/// </summary>
public sealed class ImportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-import-").FullName;
    private int _next;

    private string NewPath() => Path.Combine(_folder, $"page-{++_next}.jpg");

    private string File(string name) => Path.Combine(_folder, name);

    [Fact]
    public async Task Every_page_of_a_pdf_becomes_a_page_at_300_dpi()
    {
        var pdf = File("two.pdf");
        var page = new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 150);
        await new PdfSharpExporter().ExportAsync([new ExportPage(page, null), new ExportPage(page, null)], pdf, new PdfExportOptions(), CancellationToken.None);

        var images = await new FileImporter().ImportAsync(pdf, NewPath, CancellationToken.None);

        Assert.Equal(2, images.Count);
        Assert.All(images, i => Assert.Equal(FileImporter.PdfDpi, i.Resolution));
        // The A4 page at 150 dpi is 8.27 inches wide: about 2480 pixels at 300 dpi.
        var size = await SizeAsync(images[0].Path);
        Assert.InRange(size.Width, 2470, 2490);
    }

    [Fact]
    public async Task Every_frame_of_a_tiff_becomes_a_page()
    {
        var tiff = File("three.tif");
        var page = new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 150);
        await System.IO.File.WriteAllBytesAsync(tiff, await PageEncoder.EncodeTiffAsync([page, page, page], ImageQuality.Original, CancellationToken.None));

        var images = await new FileImporter().ImportAsync(tiff, NewPath, CancellationToken.None);

        Assert.Equal(3, images.Count);
        Assert.All(images, i => Assert.Equal(150, i.Resolution));
    }

    [Fact]
    public async Task Transparent_pictures_are_put_on_white_paper()
    {
        var png = File("clear.png");
        await WritePngAsync(png, new byte[40 * 30 * 4]); // fully transparent

        var image = Assert.Single(await new FileImporter().ImportAsync(png, NewPath, CancellationToken.None));

        var pixels = await WindowsImageCodec.LoadBgraAsync(image.Path, null, CancellationToken.None);
        Assert.True(pixels.Pixels.Average(b => b) > 250, "the page should be white");
        // A PNG without a stated resolution gets the fallback, not 96 dpi.
        Assert.Equal(FileImporter.FallbackDpi, image.Resolution);
    }

    [Theory]
    [InlineData("notes.txt", "hello")]
    [InlineData("broken.jpg", "not a picture")]
    public async Task Files_that_are_not_pictures_give_a_clear_error(string name, string content)
    {
        var path = File(name);
        await System.IO.File.WriteAllTextAsync(path, content);

        var error = await Assert.ThrowsAsync<DomainException>(() => new FileImporter().ImportAsync(path, NewPath, CancellationToken.None));
        Assert.Equal(ErrorCode.FileNotSupported, error.Code);
        Assert.Equal(name, error.Arguments[0]);
    }

    private static async Task<(int Width, int Height)> SizeAsync(string path)
    {
        var image = await WindowsImageCodec.LoadBgraAsync(path, null, CancellationToken.None);
        return (image.Width, image.Height);
    }

    private static async Task WritePngAsync(string path, byte[] bgra)
    {
        await using var output = System.IO.File.Create(path);
        using var stream = output.AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, 40, 30, 96, 96, bgra);
        await encoder.FlushAsync();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }
}
