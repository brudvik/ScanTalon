using ScanTalon.Application.Abstractions;
using ScanTalon.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Recovery after a crash: the folder of a run that left a journal behind is kept and offered, its
/// pages can be adopted or discarded, and a clean run offers nothing.
/// </summary>
public sealed class RecoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ScanTalonTests", Guid.NewGuid().ToString("N"));

    private DiskPageStore NewStore() => new(_root, NullLogger<DiskPageStore>.Instance);

    private static SessionJournal Journal(DiskPageStore store) => new(store, NullLogger<SessionJournal>.Instance);

    /// <summary>A folder as a crashed run leaves it: images and a journal, but no live lock.</summary>
    private string CrashedRun(params (string File, int Rotation)[] pages)
    {
        var folder = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        foreach (var (file, _) in pages) File.WriteAllBytes(Path.Combine(folder, file), [1, 2, 3]);
        var entries = string.Join(",", pages.Select(p => $$"""{"File":"{{p.File}}","Resolution":300,"Rotation":{{p.Rotation}}}"""));
        File.WriteAllText(Path.Combine(folder, DiskPageStore.JournalFileName), $"[{entries}]");
        return folder;
    }

    [Fact]
    public void The_pages_of_a_crashed_run_are_offered_and_can_be_adopted()
    {
        Directory.CreateDirectory(_root);
        var crashed = CrashedRun(("a.jpg", 0), ("b.jpg", 90), ("gone.jpg", 0));
        File.Delete(Path.Combine(crashed, "gone.jpg"));

        using var store = NewStore();
        var journal = Journal(store);

        var session = Assert.Single(journal.FindRecoverable());
        Assert.Equal(2, session.PageCount);

        var pages = journal.Adopt(session.Id);
        Assert.Equal(2, pages.Count);
        Assert.Equal(90, pages[1].Rotation);
        Assert.All(pages, p => Assert.Equal(store.Folder, Path.GetDirectoryName(p.ImagePath)));
        Assert.All(pages, p => Assert.True(File.Exists(p.ImagePath)));
        Assert.False(Directory.Exists(crashed));
        Assert.Empty(journal.FindRecoverable());
    }

    [Fact]
    public void Discarding_deletes_the_left_behind_pages()
    {
        Directory.CreateDirectory(_root);
        var crashed = CrashedRun(("a.jpg", 0));
        using var store = NewStore();
        var journal = Journal(store);

        journal.Discard(Assert.Single(journal.FindRecoverable()).Id);

        Assert.False(Directory.Exists(crashed));
    }

    [Fact]
    public void A_run_that_ends_cleanly_leaves_nothing_to_restore()
    {
        using (var ended = NewStore())
        {
            var image = ended.NewPath();
            File.WriteAllBytes(image, [1]);
            Journal(ended).Write([new JournalPage(image, 300, 0)]);
        }

        using var next = NewStore();
        Assert.Empty(Journal(next).FindRecoverable());
    }

    [Fact]
    public void An_empty_document_removes_the_journal()
    {
        using var store = NewStore();
        var journal = Journal(store);
        journal.Write([new JournalPage(store.NewPath(), 300, 0)]);
        journal.Write([]);

        Assert.False(File.Exists(Path.Combine(store.Folder, DiskPageStore.JournalFileName)));
    }

    [Fact]
    public void A_running_window_is_never_offered_to_another()
    {
        using var first = NewStore();
        var image = first.NewPath();
        File.WriteAllBytes(image, [1]);
        Journal(first).Write([new JournalPage(image, 300, 0)]);

        using var second = NewStore();
        Assert.Empty(Journal(second).FindRecoverable());
    }

    [Fact]
    public void Damaged_entries_are_skipped()
    {
        Directory.CreateDirectory(_root);
        var folder = CrashedRun(("a.jpg", 0));
        File.WriteAllText(Path.Combine(folder, DiskPageStore.JournalFileName),
            """[null,{"File":null,"Resolution":300,"Rotation":0},{"File":"../x.jpg","Resolution":300,"Rotation":0},{"File":"a.jpg","Resolution":300,"Rotation":0}]""");
        using var store = NewStore();

        Assert.Equal(1, Assert.Single(Journal(store).FindRecoverable()).PageCount);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
