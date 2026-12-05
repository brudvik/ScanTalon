using ScanTalon.Application.Abstractions;
using ScanTalon.Infrastructure.Imaging;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>The two finishing steps of flattening a book page: widening the text squeezed at the spine, and lifting the spine's shadow.</summary>
public class StretchAndShadowTests
{
    /// <summary>Rows of five-letter words; from <paramref name="squeezedFrom"/> on, their letters are only <paramref name="squeeze"/> as wide.</summary>
    private static List<RecognizedWord> Words(double squeezedFrom, double squeeze)
    {
        var words = new List<RecognizedWord>();
        for (var row = 0; row < 20; row++)
        {
            var x = 50.0;
            while (x < 800)
            {
                var width = 5 * 10 * (x >= squeezedFrom ? squeeze : 1);
                words.Add(new RecognizedWord("words", x, 40 + row * 30, width, 16));
                x += width + 12;
            }
        }
        return words;
    }

    [Fact]
    public void Text_squeezed_towards_one_side_is_widened_there_and_the_margin_beyond_gives_way()
    {
        var profile = PageStretcher.Profile(Words(squeezedFrom: 600, squeeze: 0.7), width: 1000);

        Assert.NotNull(profile);
        Assert.Equal(1, profile[300]);            // the middle keeps its letters
        Assert.InRange(profile[700], 1.3, 1.5);   // squeezed to 0.7: widened by about 1/0.7
        Assert.True(profile[900] < 1);            // the margin on the spine's side takes it up
        Assert.InRange(profile.Sum(), 990, 1010); // so the page keeps its width
    }

    [Fact]
    public void Text_with_even_letters_is_not_stretched() =>
        Assert.Null(PageStretcher.Profile(Words(squeezedFrom: 2000, squeeze: 1), width: 1000));

    [Fact]
    public void Narrow_letters_in_the_middle_of_the_page_are_not_taken_for_a_spine()
    {
        var words = Words(squeezedFrom: 2000, squeeze: 1)
            .Select(w => w.X is > 350 and < 500 ? w with { Width = w.Width * 0.7 } : w).ToList();
        Assert.Null(PageStretcher.Profile(words, width: 1000));
    }

    [Fact]
    public void Stretching_keeps_the_size_and_moves_the_columns_outward()
    {
        const int width = 100, height = 2;
        var pixels = Enumerable.Repeat((byte)255, width * height * 4).ToArray();
        for (var y = 0; y < height; y++) { var at = (y * width + 60) * 4; pixels[at] = pixels[at + 1] = pixels[at + 2] = 0; }
        // Columns 50-69 widened by half (20 become 30), the 30 after them squeezed to 20: the page keeps its width.
        var profile = Enumerable.Range(0, width).Select(x => x is >= 50 and < 70 ? 1.5 : x >= 70 ? 2 / 3.0 : 1.0).ToArray();

        var stretched = PageStretcher.Stretch(pixels, width, height, profile);

        Assert.Equal(pixels.Length, stretched.Length);
        var darkest = Enumerable.Range(0, width).OrderBy(x => stretched[x * 4]).First();
        Assert.InRange(darkest, 63, 67); // column 60 lands at 50 + 10 x 1.5 = 65
    }

    [Fact]
    public void The_shadow_along_the_spine_is_lifted_and_the_ink_stays_dark()
    {
        const int width = 400, height = 300;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            // Paper at 230, darkening to half towards the right edge, with a dark letter stroke every 20 pixels.
            var shade = x < 280 ? 1 : 1 - 0.5 * (x - 280) / 120.0;
            var ink = x % 20 < 3 && y % 30 < 15;
            var v = (byte)((ink ? 30 : 230) * shade);
            var at = (y * width + x) * 4;
            pixels[at] = pixels[at + 1] = pixels[at + 2] = v;
            pixels[at + 3] = 255;
        }

        ShadowLifter.Lift(pixels, width, height);

        int Paper(int x) => pixels[(200 * width + x) * 4 + 1];
        Assert.InRange(Paper(105), 220, 240);  // the lit paper is left as it was
        Assert.InRange(Paper(385), 190, 255);  // the shadow at the edge, from about 130, back near the paper's 230
        Assert.True(pixels[(5 * width + 380) * 4 + 1] < 110); // a letter in the shadow is still dark
    }

    [Fact]
    public void A_dark_picture_on_the_page_is_not_taken_for_shadow()
    {
        const int width = 400, height = 300;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            // Paper at 230 with a dark photo of 120 x 90 pixels in the middle.
            var v = (byte)(x is >= 140 and < 260 && y is >= 100 and < 190 ? 60 : 230);
            var at = (y * width + x) * 4;
            pixels[at] = pixels[at + 1] = pixels[at + 2] = v;
            pixels[at + 3] = 255;
        }

        ShadowLifter.Lift(pixels, width, height);

        Assert.InRange(pixels[(145 * width + 200) * 4 + 1], 50, 75); // the photo keeps its darkness
        Assert.InRange(pixels[(20 * width + 20) * 4 + 1], 225, 235); // and the paper its brightness
    }

    [Fact]
    public void A_coloured_panel_down_the_whole_page_is_not_taken_for_shadow()
    {
        const int width = 400, height = 300;
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            // White paper with a blue panel down the left third, full height, as in a brochure.
            var blue = x < 130;
            var at = (y * width + x) * 4;
            (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = blue ? ((byte)200, (byte)150, (byte)90, (byte)255) : ((byte)235, (byte)235, (byte)235, (byte)255);
        }

        ShadowLifter.Lift(pixels, width, height);

        var panel = (200 * width + 40) * 4;
        Assert.Equal((200, 150, 90), ((int)pixels[panel], (int)pixels[panel + 1], (int)pixels[panel + 2]));
    }
}
