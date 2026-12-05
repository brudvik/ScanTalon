using MediatR;
using ScanTalon.Application.Documents;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Imaging;
using ScanTalon.Infrastructure.Separators;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Splitting a stack: the printed separator sheet is recognized after a round trip through PDF and
/// rendering, other pages are not, and the splitter groups pages correctly.
/// </summary>
public sealed class SeparatorTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-sep-").FullName;

    /// <summary>Writes a separator sheet and renders it as a scanner would deliver it (200 dpi JPEG).</summary>
    private async Task<string> ScannedSheetAsync()
    {
        var pdf = Path.Combine(_folder, "sheet.pdf");
        await new QrSeparatorSheets().WriteAsync(pdf, "Skilleark", "Legg dette arket foran hvert dokument.", CancellationToken.None);
        var pages = await PdfPageRenderer.RenderAsync(pdf, 200, i => Path.Combine(_folder, $"sheet-{i}.jpg"), CancellationToken.None);
        return Assert.Single(pages).Path;
    }

    [Fact]
    public async Task A_printed_separator_sheet_is_recognized()
    {
        Assert.True(await new QrSeparatorSheets().IsSeparatorAsync(await ScannedSheetAsync(), CancellationToken.None));
    }

    [Theory]
    [InlineData("text.jpg")]
    [InlineData("blank-glass.jpg")]
    public async Task Other_pages_are_not_separators(string name)
    {
        Assert.False(await new QrSeparatorSheets().IsSeparatorAsync(ImagingTests.Page(name), CancellationToken.None));
    }

    [Fact]
    public async Task The_stack_is_split_at_separator_sheets_and_their_blank_backs()
    {
        var sheet = await ScannedSheetAsync();
        var pages = new[] { "text.jpg", "SHEET", "blank-glass.jpg", "text-skewed-3.jpg", "one-line.jpg", "SHEET" }
            .Select(n => new ScannedPage(Guid.NewGuid(), n == "SHEET" ? sheet : ImagingTests.Page(n), 200))
            .ToList();

        var groups = await Splitter().SplitAsync(pages, SplitMode.SeparatorSheets, CancellationToken.None);

        Assert.Equal(2, groups.Count);
        Assert.Equal([pages[0].Id], groups[0].Select(p => p.Id));
        Assert.Equal([pages[3].Id, pages[4].Id], groups[1].Select(p => p.Id));
    }

    [Fact]
    public async Task The_stack_is_split_at_blank_pages_and_runs_of_them_count_once()
    {
        var pages = new[] { "text.jpg", "blank-glass.jpg", "blank-show-through.jpg", "one-line.jpg" }
            .Select(n => new ScannedPage(Guid.NewGuid(), ImagingTests.Page(n), 200))
            .ToList();

        var groups = await Splitter().SplitAsync(pages, SplitMode.BlankPages, CancellationToken.None);

        Assert.Equal([[pages[0].Id], [pages[3].Id]], groups.Select(g => g.Select(p => p.Id).ToArray()).ToArray());
    }

    [Fact]
    public async Task Without_splitting_the_stack_stays_whole()
    {
        var pages = new[] { new ScannedPage(Guid.NewGuid(), ImagingTests.Page("blank-glass.jpg"), 200), new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 200) };
        Assert.Single(await Splitter().SplitAsync(pages, SplitMode.None, CancellationToken.None));
    }

    private static StackSplitter Splitter() => new(new WindowsPageImageProcessor(), new QrSeparatorSheets(), new NoPublisher());

    /// <summary>Progress goes nowhere in these tests.</summary>
    private sealed class NoPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }
}
