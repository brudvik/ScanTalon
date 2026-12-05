using ScanTalon.Application.Abstractions;
using ScanTalon.Infrastructure.Imaging;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Flattening a curved page, on a synthetic page: lines of black word blocks that bow like a book page
/// towards the spine, with the boxes text recognition would report for them.
/// </summary>
public class PageFlattenerTests
{
    private const int Width = 1200;
    private const int Height = 900;
    private const int WordHeight = 18;

    /// <summary>The line's centre at x: lowest in the middle of the page by <paramref name="bow"/> pixels, as a page that sags.</summary>
    private static double Centre(double baseY, double x, double bow) => baseY + bow * (1 - Math.Pow((x - Width / 2.0) / (Width / 2.0), 2));

    /// <summary>A page of 8 lines, 12 words each, bowing by <paramref name="bow"/> pixels.</summary>
    private static (byte[] Pixels, RecognizedText Text) Page(double bow)
    {
        var pixels = Enumerable.Repeat((byte)255, Width * Height * 4).ToArray();
        var words = new List<RecognizedWord>();
        for (var line = 0; line < 8; line++)
        {
            var baseY = 120 + line * 80;
            for (var word = 0; word < 12; word++)
            {
                var x = 60 + word * 90;
                var y = Centre(baseY, x + 35, bow) - WordHeight / 2.0;
                words.Add(new RecognizedWord("word", x, y, 70, WordHeight));
                for (var py = (int)y; py < (int)y + WordHeight; py++)
                for (var px = x; px < x + 70; px++)
                {
                    var at = (py * Width + px) * 4;
                    pixels[at] = pixels[at + 1] = pixels[at + 2] = 0;
                }
            }
        }
        return (pixels, new RecognizedText(Width, Height, words));
    }

    /// <summary>The middle row of the dark pixels in a narrow column around x, between two heights.</summary>
    private static double DarkMiddle(byte[] pixels, int x, int top, int bottom)
    {
        var rows = new List<int>();
        for (var y = top; y < bottom; y++)
            if (pixels[(y * Width + x) * 4] < 128) rows.Add(y);
        return rows.Count == 0 ? double.NaN : rows.Average();
    }

    [Fact]
    public void Bent_lines_come_out_straight()
    {
        var (pixels, text) = Page(bow: 30);
        // Before: the line is 30 pixels lower in the middle than at the edges.
        Assert.True(DarkMiddle(pixels, 635, 100, 200) - DarkMiddle(pixels, 95, 100, 200) > 15);

        var (outcome, flat) = WindowsPageFlattener.Flatten(pixels, Width, Height, 0, text);

        Assert.Equal(FlattenOutcome.Flattened, outcome);
        for (var line = 1; line < 7; line++)
        {
            // Each line goes where its middle was: about 30 pixels below its ends.
            var target = 120 + line * 80 + 30;
            var band = (Top: (int)target - 35, Bottom: (int)target + 35);
            var left = DarkMiddle(flat!, 95, band.Top, band.Bottom);
            var middle = DarkMiddle(flat!, 635, band.Top, band.Bottom);
            var right = DarkMiddle(flat!, 1095, band.Top, band.Bottom);
            Assert.InRange(Math.Abs(left - middle), 0, 3);
            Assert.InRange(Math.Abs(right - middle), 0, 3);
        }
    }

    [Fact]
    public void A_flat_page_is_left_alone() =>
        Assert.Equal(FlattenOutcome.AlreadyFlat, WindowsPageFlattener.Flatten(Page(bow: 0).Pixels, Width, Height, 0, Page(bow: 0).Text).Outcome);

    [Fact]
    public void A_page_with_a_few_words_is_not_enough_to_go_by()
    {
        var (pixels, text) = Page(bow: 30);
        var few = new RecognizedText(Width, Height, text.Words.Take(14).ToList());
        Assert.Equal(FlattenOutcome.NotEnoughText, WindowsPageFlattener.Flatten(pixels, Width, Height, 0, few).Outcome);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Quarter_turns_lose_nothing_and_turn_back(int degrees)
    {
        var pixels = new byte[3 * 2 * 4];
        for (var i = 0; i < pixels.Length; i++) pixels[i] = (byte)i;
        var (turned, w, h) = PageFlattener.QuarterTurn(pixels, 3, 2, degrees);
        Assert.Equal(degrees == 180 ? (3, 2) : (2, 3), (w, h));
        Assert.Equal(pixels, PageFlattener.QuarterTurn(turned, w, h, 360 - degrees).Pixels);
    }

    [Fact]
    public void A_quarter_turn_clockwise_puts_the_top_left_pixel_top_right()
    {
        var pixels = new byte[3 * 2 * 4];
        pixels[0] = 9; // top left of a 3 x 2 image
        var (turned, w, _) = PageFlattener.QuarterTurn(pixels, 3, 2, 90);
        Assert.Equal(9, turned[(0 * w + (w - 1)) * 4]);
    }
}
