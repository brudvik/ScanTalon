using ScanTalon.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// The page store keeps one folder per running app: a second window must not delete the first one's
/// pages, while the leftovers of ended (or crashed) runs are cleaned up on start.
/// </summary>
public sealed class DiskPageStoreTests : IDisposable
{
    /// <summary>A private root folder per test, removed afterwards.</summary>
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ScanTalonTests", Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private DiskPageStore NewStore() => new(_root, NullLogger<DiskPageStore>.Instance);

    [Fact]
    public async Task A_second_instance_keeps_the_pages_of_a_running_one()
    {
        using var first = NewStore();
        var page = await first.SaveAsync([1, 2, 3], CancellationToken.None);

        using var second = NewStore();

        Assert.True(File.Exists(page));
        Assert.NotEqual(first.Folder, second.Folder);
    }

    [Fact]
    public async Task Pages_of_an_ended_instance_are_removed_on_the_next_start()
    {
        string folder;
        using (var ended = NewStore())
        {
            folder = ended.Folder;
            await ended.SaveAsync([1], CancellationToken.None);
        }
        // Simulate a crash: the folder survives, but nobody holds its lock file any more.
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "left.jpg"), [1]);

        using var next = NewStore();

        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task Delete_ignores_case_but_never_touches_files_outside_its_folder()
    {
        using var store = NewStore();
        var page = await store.SaveAsync([1], CancellationToken.None);
        var outside = Path.Combine(_root, "outside.jpg");
        await File.WriteAllBytesAsync(outside, [1]);

        store.Delete(page.ToUpperInvariant());
        store.Delete(outside);

        Assert.False(File.Exists(page));
        Assert.True(File.Exists(outside));
    }
}
