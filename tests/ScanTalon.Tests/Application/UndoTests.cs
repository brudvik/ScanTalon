using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Tests.Application;

/// <summary>
/// Undo and redo: states are restored, images of deleted pages live as long as a state needs them,
/// and changes that change nothing leave no undo step.
/// </summary>
public class UndoTests
{
    private readonly DocumentSession _session = new();
    private readonly RecordingStore _store = new();
    private readonly DocumentHistory _history;

    public UndoTests() => _history = new DocumentHistory(_session, _store);

    private ScannedPage Add(string image)
    {
        var page = new ScannedPage(Guid.NewGuid(), image, 300);
        Change(() => _session.Document.Add(page));
        return page;
    }

    /// <summary>Runs a change the way the pipeline does.</summary>
    private void Change(Action change)
    {
        var begun = _history.Begin();
        change();
        _history.Finish(begun);
    }

    private IEnumerable<string> Images => _session.Document.Pages.Select(p => p.ImagePath);

    [Fact]
    public void A_deleted_page_comes_back_with_its_image_and_rotation()
    {
        Add("a.jpg");
        var b = Add("b.jpg");
        Change(() => _session.Document.Rotate(b.Id, 90));
        Change(() =>
        {
            _session.Document.Remove(b.Id);
            _history.Release(b.ImagePath);
        });

        Assert.Empty(_store.Deleted); // an undo state still shows b
        Assert.True(_history.Undo());
        Assert.Equal(["a.jpg", "b.jpg"], Images);
        Assert.Equal(90, _session.Document.Get(b.Id).Rotation);

        Assert.True(_history.Redo());
        Assert.Equal(["a.jpg"], Images);
    }

    [Fact]
    public void A_new_change_after_undo_forgets_redo_and_deletes_images_nothing_needs()
    {
        Add("a.jpg");
        Add("b.jpg");
        _history.Undo(); // b is gone from the document, kept for redo
        Assert.True(_history.CanRedo);

        Add("c.jpg");

        Assert.False(_history.CanRedo);
        Assert.Equal(["b.jpg"], _store.Deleted);
    }

    [Fact]
    public void A_change_that_changes_nothing_leaves_no_undo_step()
    {
        var page = Add("a.jpg");
        Change(() => _session.Document.Move(page.Id, 0));

        _history.Undo();
        Assert.Empty(Images);
        Assert.False(_history.CanUndo);
    }

    [Fact]
    public void Only_the_last_changes_can_be_undone_and_older_images_are_deleted()
    {
        var first = Add("first.jpg");
        Change(() =>
        {
            _session.Document.Remove(first.Id);
            _history.Release(first.ImagePath);
        });
        for (var i = 0; i < DocumentHistory.Depth; i++) Add($"p{i}.jpg");

        Assert.Contains("first.jpg", _store.Deleted);
        var undone = 0;
        while (_history.Undo()) undone++;
        Assert.Equal(DocumentHistory.Depth, undone);
    }

    [Fact]
    public void Undo_waits_while_a_duplex_scan_expects_its_backs()
    {
        Add("a.jpg");
        _session.Document.StartDuplexFronts();
        _session.Document.AddDuplexFront(new ScannedPage(Guid.NewGuid(), "front.jpg", 300));

        Assert.False(_history.CanUndo);
        Assert.False(_history.Undo());
    }

    /// <summary>A page store that only records what was deleted.</summary>
    private sealed class RecordingStore : IPageStore
    {
        public List<string> Deleted { get; } = [];

        public Task<string> SaveAsync(byte[] image, CancellationToken cancellationToken) => throw new NotSupportedException();

        public string NewPath() => Guid.NewGuid() + ".jpg";

        public void Delete(string imagePath) => Deleted.Add(imagePath);
    }
}
