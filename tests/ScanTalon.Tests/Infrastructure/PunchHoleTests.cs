using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Imaging;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Punch holes and the eraser: round holes near the edge are filled with the paper's colour, while
/// text, squares and anything in the middle of the page stay; an erased part takes the colour around it.
/// </summary>
public class PunchHoleTests
{
    /// <summary>An A4 page at 150 dpi (1240 × 1754), light grey paper.</summary>
    private const int W = 1240, H = 1754, Dpi = 150, Paper = 235;

    private static byte[] Page()
    {
        var bgra = new byte[W * H * 4];
        for (var i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = bgra[i + 1] = bgra[i + 2] = Paper;
            bgra[i + 3] = 255;
        }
        return bgra;
    }

    private static double Mm(double mm) => mm * Dpi / 25.4;

    /// <summary>Paints the pixels for which <paramref name="inside"/> is true dark grey.</summary>
    private static void Paint(byte[] bgra, Func<int, int, bool> inside, byte value = 40)
    {
        for (var y = 0; y < H; y++)
        for (var x = 0; x < W; x++)
        {
            if (!inside(x, y)) continue;
            var at = (y * W + x) * 4;
            bgra[at] = bgra[at + 1] = bgra[at + 2] = value;
        }
    }

    private static Func<int, int, bool> Circle(double cx, double cy, double radius) =>
        (x, y) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= radius * radius;

    private static int Grey(byte[] bgra, double x, double y) => bgra[((int)y * W + (int)x) * 4 + 1];

    [Fact]
    public void Two_holes_near_the_left_edge_are_filled_and_the_rest_stays()
    {
        var page = Page();
        double holeX = Mm(12), upper = H / 2.0 - Mm(40), lower = H / 2.0 + Mm(40), r = Mm(3);
        Paint(page, Circle(holeX, upper, r));
        Paint(page, Circle(holeX, lower, r));
        Paint(page, (x, y) => x > Mm(5) && x < Mm(11) && y > Mm(20) && y < Mm(26)); // a square mark in the margin
        Paint(page, Circle(W / 2.0, H / 2.0, r));                                     // a dot in the middle of the page

        var filled = PunchHoles.Remove(page, W, H, Dpi);

        Assert.Equal(2, filled);
        Assert.InRange(Grey(page, holeX, upper), Paper - 5, Paper + 5);
        Assert.InRange(Grey(page, holeX + r, lower), Paper - 5, Paper + 5); // the rim too
        Assert.Equal(40, Grey(page, Mm(8), Mm(23)));
        Assert.Equal(40, Grey(page, W / 2.0, H / 2.0));
    }

    [Fact]
    public void Rings_and_small_dots_near_the_edge_are_not_holes()
    {
        var page = Page();
        // A letter "o" (a ring) and a bullet (2 mm) in the margin.
        Paint(page, (x, y) => Circle(Mm(12), Mm(60), Mm(3))(x, y) && !Circle(Mm(12), Mm(60), Mm(2.2))(x, y));
        Paint(page, Circle(Mm(12), Mm(90), Mm(1)));

        Assert.Equal(0, PunchHoles.Remove(page, W, H, Dpi));
    }

    [Fact]
    public void An_erased_part_takes_the_colour_of_the_paper_around_it()
    {
        var page = Page();
        Paint(page, (x, y) => x is >= 100 and < 200 && y is >= 100 and < 200);

        ImageEraser.Erase(page, W, H, new PageArea(90.0 / W, 90.0 / H, 120.0 / W, 120.0 / H));

        Assert.Equal(Paper, Grey(page, 150, 150));
        Assert.Equal(Paper, Grey(page, 100, 100));
    }
}
