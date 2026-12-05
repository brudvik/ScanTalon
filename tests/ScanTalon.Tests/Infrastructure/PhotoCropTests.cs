using ScanTalon.Infrastructure.Imaging;
using ScanTalon.Simulator;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Photos on the glass: the simulator's page with three coloured "photos" (one straight, one turned 4°
/// and one turned -6°) is cut into three straightened pictures of the right size; documents and blank
/// glass give none.
/// </summary>
public sealed class PhotoCropTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-photos-").FullName;
    private int _next;

    private string NewPath() => Path.Combine(_folder, $"photo-{++_next}.jpg");

    /// <summary>The simulator's photos page, A4 at 150 dpi (1275 × 1754 pixels).</summary>
    private string PhotosPage()
    {
        var path = Path.Combine(_folder, "glass.jpg");
        File.WriteAllBytes(path, PageRenderer.Render(new JobSettings("Platen", "RGB24", 150, 2550, 3508, false), 1, photos: true));
        return path;
    }

    [Fact]
    public async Task Three_photos_are_found_with_their_angles()
    {
        var gray = await WindowsImageCodec.LoadGrayAsync(PhotosPage(), 1275, CancellationToken.None);

        var areas = PhotoFinder.Find(gray);

        Assert.Equal(3, areas.Count);
        // Reading order: the red one at the top, the green one in the middle, the blue one at the bottom.
        Assert.InRange(areas[0].CenterY, 1754 * 0.15, 1754 * 0.19);
        Assert.InRange(areas[1].CenterX, 1275 * 0.68, 1275 * 0.72);
        Assert.InRange(areas[2].CenterY, 1754 * 0.73, 1754 * 0.77);
        Assert.InRange(areas[0].Degrees, -0.5, 0.5);
        Assert.InRange(areas[1].Degrees, 3, 5);
        Assert.InRange(areas[2].Degrees, -7, -5);
        // The green photo is 40 % of the width by 17 % of the height.
        Assert.InRange(areas[1].Width, 1275 * 0.40 * 0.97, 1275 * 0.40 * 1.03);
        Assert.InRange(areas[1].Height, 1754 * 0.17 * 0.95, 1754 * 0.17 * 1.05);
    }

    [Fact]
    public async Task The_photos_are_cut_out_straight_without_the_lid()
    {
        var paths = await new PhotoCropper().CropAsync(PhotosPage(), 150, NewPath, CancellationToken.None);

        Assert.Equal(3, paths.Count);
        var blue = await WindowsImageCodec.LoadBgraAsync(paths[2], null, CancellationToken.None);
        Assert.InRange(blue.Width, 1275 * 0.42 * 0.95, 1275 * 0.42 * 1.05);
        // Straightened and tightly cut: the corners are the photo's colour, not the white lid.
        foreach (var (x, y) in new[] { (8, 8), (blue.Width - 9, 8), (8, blue.Height - 9), (blue.Width - 9, blue.Height - 9) })
        {
            var at = (y * blue.Width + x) * 4;
            Assert.True(blue.Pixels[at] > blue.Pixels[at + 2] + 40, $"corner {x},{y} should be blue");
        }
    }

    [Theory]
    [InlineData("text.jpg")]
    [InlineData("blank-glass.jpg")]
    public async Task Documents_and_empty_glass_have_no_photos(string name)
    {
        Assert.Empty(await new PhotoCropper().CropAsync(ImagingTests.Page(name), 150, NewPath, CancellationToken.None));
    }

    [Fact]
    public void A_letter_with_a_dark_logo_is_not_taken_for_photos()
    {
        // White paper on the white lid: a solid logo block and lines of text, no photo.
        var pixels = Enumerable.Repeat((byte)250, 850 * 1200).ToArray();
        void Fill(int x0, int y0, int w, int h, byte v)
        {
            for (var y = y0; y < y0 + h; y++)
            for (var x = x0; x < x0 + w; x++) pixels[y * 850 + x] = v;
        }
        Fill(80, 80, 200, 120, 30); // the logo
        for (var line = 0; line < 30; line++)
            for (var word = 0; word < 8; word++) Fill(80 + word * 85, 300 + line * 25, 60, 8, 40); // text

        Assert.Empty(PhotoFinder.Find(new GrayImage(850, 1200, pixels)));
    }

    [Fact]
    public void The_convex_hull_leaves_out_inner_points()
    {
        var hull = Geometry.ConvexHull([(0, 0), (4, 0), (4, 4), (0, 4), (2, 2), (1, 3), (4, 2)]);
        Assert.Equal(4, hull.Count);
        Assert.DoesNotContain((2.0, 2.0), hull);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }
}
