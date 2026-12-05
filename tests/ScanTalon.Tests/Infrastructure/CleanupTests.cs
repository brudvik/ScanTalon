using ScanTalon.Infrastructure.Imaging;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Cleaning up pages: grey paper becomes white while the ink stays dark, and black and white keeps
/// text that sits on a shaded part of the page.
/// </summary>
public class CleanupTests
{
    /// <summary>A grey page (paper 180) with a dark bar (ink 60) across the middle.</summary>
    private static byte[] GreyPage(int width, int height, Func<int, int, int>? paper = null)
    {
        var bgra = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var value = y >= height / 2 - 2 && y < height / 2 + 2 && x > 10 && x < width - 10 ? 60 : paper?.Invoke(x, y) ?? 180;
            var at = (y * width + x) * 4;
            bgra[at] = bgra[at + 1] = bgra[at + 2] = (byte)value;
            bgra[at + 3] = 255;
        }
        return bgra;
    }

    private static int Grey(byte[] bgra, int width, int x, int y) => bgra[(y * width + x) * 4 + 1];

    [Fact]
    public void Grey_paper_becomes_white_and_the_ink_stays_dark()
    {
        var page = GreyPage(100, 100);
        ImageCleaner.WhitenPaper(page);

        Assert.Equal(255, Grey(page, 100, 5, 5));
        Assert.True(Grey(page, 100, 50, 50) < 40);
    }

    [Fact]
    public void Black_and_white_keeps_a_large_dark_area_solid()
    {
        // A dark bar 60 px high: far wider than the neighbourhood, so only its own darkness keeps it black.
        var page = GreyPage(200, 200, (_, y) => y is >= 40 and < 100 ? 80 : 230);
        ImageCleaner.BlackAndWhite(page, 200, 200, 150);

        Assert.Equal(0, Grey(page, 200, 100, 70)); // the middle of the bar
        Assert.Equal(255, Grey(page, 200, 100, 150));
    }

    [Fact]
    public void Black_and_white_keeps_text_on_a_shadow_and_clears_the_shadow()
    {
        // The left half of the page lies in a shadow (100) that is darker than the ink on white elsewhere would be.
        var page = GreyPage(200, 100, (x, _) => x < 100 ? 100 : 230);
        ImageCleaner.BlackAndWhite(page, 200, 100, 150);

        Assert.All(Enumerable.Range(0, page.Length / 4), i => Assert.Contains(page[i * 4], new byte[] { 0, 255 }));
        Assert.Equal(255, Grey(page, 200, 50, 10)); // the shadow is paper
        Assert.Equal(0, Grey(page, 200, 50, 50));   // the text in it is ink
        Assert.Equal(0, Grey(page, 200, 150, 50));
    }
}
