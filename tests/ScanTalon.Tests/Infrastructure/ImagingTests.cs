using ScanTalon.Infrastructure.Imaging;
using Xunit.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Blank-page and skew detection on synthetic scans (tools/make-test-pages.ps1) and a real blank scan from a scanner,
/// plus straightening and rotation.
/// </summary>
/// <remarks>
/// The images go through the same Windows decoder and the same ~100 dpi downscale as in the app, so the
/// thresholds are tested on what the detectors really see. Measured values are written to the test output
/// to make it easy to see how close a fixture is to a threshold.
/// </remarks>
public class ImagingTests(ITestOutputHelper output)
{
    /// <summary>Full path of a page image in Fixtures/pages. Also used by the OCR and PDF tests.</summary>
    internal static string Page(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "pages", name);

    /// <summary>Loads a fixture page as the analysis sees it: grayscale, scaled to the analysis width.</summary>
    private static Task<GrayImage> Load(string name) =>
        WindowsImageCodec.LoadGrayAsync(Page(name), WindowsPageImageProcessor.AnalysisWidth, CancellationToken.None);

    [Theory]
    [InlineData("blank-glass.jpg", true)]           // real empty scan from a scanner's glass
    [InlineData("blank-show-through.jpg", true)]    // faint text from the back must not count as ink
    [InlineData("one-line.jpg", false)]
    [InlineData("text.jpg", false)]
    [InlineData("text-skewed-3.jpg", false)]
    public async Task Tells_blank_pages_from_pages_with_content(string page, bool blank)
    {
        var image = await Load(page);

        var ink = BlankPageDetector.CountInk(image);
        output.WriteLine($"{page}: {ink} ink pixels (blank at ≤ {BlankPageDetector.MaxInkPixels})");

        Assert.Equal(blank, BlankPageDetector.IsBlank(image));
    }

    [Fact]
    public async Task A_single_short_line_is_well_above_the_blank_limit()
    {
        // Margin matters: a signature page must never be thrown away.
        var ink = BlankPageDetector.CountInk(await Load("one-line.jpg"));

        Assert.True(ink > BlankPageDetector.MaxInkPixels * 3, $"Only {ink} ink pixels");
    }

    [Theory]
    [InlineData("text.jpg", 0.0)]
    [InlineData("text-skewed-3.jpg", 3.0)]
    [InlineData("text-skewed-minus-1.5.jpg", -1.5)]
    public async Task Finds_the_skew_of_a_page(string page, double expected)
    {
        var skew = SkewDetector.Detect(await Load(page));
        output.WriteLine($"{page}: {skew:0.00}°");

        Assert.InRange(skew, expected - 0.2, expected + 0.2);
    }

    [Theory]
    [InlineData("blank-glass.jpg")]
    [InlineData("blank-show-through.jpg")]
    // Too little ink for a clear peak: the detector must answer 0 instead of guessing.
    public async Task Gives_no_skew_for_empty_pages(string page) =>
        Assert.Equal(0, SkewDetector.Detect(await Load(page)));

    [Fact]
    public async Task Straightening_a_skewed_page_makes_it_straight()
    {
        var processor = new WindowsPageImageProcessor();
        var target = Path.Combine(Path.GetTempPath(), $"scantalon-test-{Guid.NewGuid():N}.jpg");
        try
        {
            // Measure, turn back by the measured angle, and measure again: the result should be about 0.
            var before = await processor.AnalyzeAsync(Page("text-skewed-3.jpg"), CancellationToken.None);
            await processor.RotateAsync(Page("text-skewed-3.jpg"), target, -before.SkewDegrees, 150, CancellationToken.None);
            var after = await processor.AnalyzeAsync(target, CancellationToken.None);
            output.WriteLine($"before {before.SkewDegrees:0.00}°, after {after.SkewDegrees:0.00}°");

            Assert.InRange(after.SkewDegrees, -0.25, 0.25);
            Assert.False(after.IsBlank);
        }
        finally
        {
            File.Delete(target);
        }
    }

    [Fact]
    public void Rotating_keeps_the_size_and_fills_corners_with_white()
    {
        // A 40 x 20 all-black BGRA image (alpha 0 too, which does not matter here).
        var black = Enumerable.Repeat((byte)0, 40 * 20 * 4).ToArray();

        var rotated = ImageRotator.Rotate(black, 40, 20, 10);

        Assert.Equal(black.Length, rotated.Length);
        Assert.Equal(255, rotated[0]);                     // top-left corner uncovered
        Assert.Equal(0, rotated[(10 * 40 + 20) * 4]);      // centre still black
    }
}
