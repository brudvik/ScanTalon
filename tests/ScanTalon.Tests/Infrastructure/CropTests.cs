using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Imaging;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Cropping a page: the area marked on the page as shown lands on the same part of the stored image
/// whatever the page's rotation, and the cut keeps the pixels exactly.
/// </summary>
public class CropTests
{
    /// <summary>Where a point of the stored image appears on screen when the page is turned clockwise by <paramref name="rotation"/>.</summary>
    private static (double U, double V) Shown(double x, double y, int rotation)
    {
        for (var turn = 0; turn < rotation / 90; turn++) (x, y) = (1 - y, x);
        return (x, y);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void The_marked_area_is_the_same_part_of_the_stored_image_at_every_rotation(int rotation)
    {
        var marked = new PageArea(0.1, 0.2, 0.3, 0.5);
        var image = marked.InImage(rotation);

        // The stored area's corners, turned as the page is shown, must span exactly the marked area.
        var corners = new[]
        {
            Shown(image.Left, image.Top, rotation), Shown(image.Left + image.Width, image.Top, rotation),
            Shown(image.Left, image.Top + image.Height, rotation), Shown(image.Left + image.Width, image.Top + image.Height, rotation)
        };
        Assert.Equal(marked.Left, corners.Min(c => c.U), 9);
        Assert.Equal(marked.Top, corners.Min(c => c.V), 9);
        Assert.Equal(marked.Left + marked.Width, corners.Max(c => c.U), 9);
        Assert.Equal(marked.Top + marked.Height, corners.Max(c => c.V), 9);
    }

    [Theory]
    [InlineData(0.1, 0.1, 0.5, 0.5, true)]
    [InlineData(0.0, 0.0, 1.0, 1.0, true)]
    [InlineData(0.1, 0.1, 0.01, 0.5, false)] // a click, not a drag
    [InlineData(0.8, 0.1, 0.5, 0.5, false)]  // over the right edge
    [InlineData(-0.1, 0.1, 0.5, 0.5, false)]
    public void Only_an_area_on_the_page_and_larger_than_a_dot_is_valid(double left, double top, double width, double height, bool valid) =>
        Assert.Equal(valid, new PageArea(left, top, width, height).IsValid);

    [Fact]
    public void The_cut_copies_the_marked_pixels_unchanged()
    {
        // 4 × 2 pixels, each with its own value: 0 1 2 3 / 4 5 6 7.
        var bgra = new byte[4 * 2 * 4];
        for (var i = 0; i < 8; i++) bgra[i * 4] = bgra[i * 4 + 1] = bgra[i * 4 + 2] = (byte)(i * 10);

        var (pixels, width, height) = ImageCropper.Crop(bgra, 4, 2, new PageArea(0.5, 0, 0.5, 1));

        Assert.Equal((2, 2), (width, height));
        Assert.Equal(new byte[] { 20, 30, 60, 70 }, Enumerable.Range(0, 4).Select(i => pixels[i * 4]).ToArray());
    }

    [Fact]
    public async Task A_page_shown_turned_is_cropped_to_the_marked_part_of_its_image()
    {
        // 200 × 100 pixels: a black left half and a white right half. Shown turned clockwise by 90°,
        // the black half is at the top; marking the top half must keep exactly the black half.
        var bgra = new byte[200 * 100 * 4];
        for (var y = 0; y < 100; y++)
        for (var x = 0; x < 200; x++)
        {
            var at = (y * 200 + x) * 4;
            bgra[at] = bgra[at + 1] = bgra[at + 2] = (byte)(x < 100 ? 0 : 255);
            bgra[at + 3] = 255;
        }
        var source = Path.Combine(Path.GetTempPath(), $"crop-{Guid.NewGuid():N}.jpg");
        var target = Path.ChangeExtension(source, ".out.jpg");
        try
        {
            await WindowsImageCodec.SaveJpegAsync(new WindowsImageCodec.Bgra(bgra, 200, 100), 300, source, CancellationToken.None);
            var marked = new PageArea(0, 0, 1, 0.5);

            await new WindowsPageImageProcessor().CropAsync(source, target, marked.InImage(90), 300, CancellationToken.None);

            var cut = await WindowsImageCodec.LoadBgraAsync(target, null, CancellationToken.None);
            Assert.Equal((100, 100), (cut.Width, cut.Height));
            Assert.True(cut.Pixels.Where((_, i) => i % 4 == 1).Average(b => b) < 20); // all black
        }
        finally
        {
            File.Delete(source);
            File.Delete(target);
        }
    }

    [Fact]
    public void The_cut_is_never_empty_and_never_leaves_the_image()
    {
        var bgra = new byte[10 * 10 * 4];
        var (_, width, height) = ImageCropper.Crop(bgra, 10, 10, new PageArea(0.99, 0.99, 0.02, 0.02));
        Assert.Equal((1, 1), (width, height));
    }
}
