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
        _history.Begin();
        change();
        _history.Finish();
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

    [Fact]
    public async Task Deleting_several_pages_is_one_step_and_nothing_is_removed_when_one_is_missing()
    {
        var a = Add("a.jpg");
        var b = Add("b.jpg");
        var c = Add("c.jpg");
        var handlers = new ScanTalon.Application.Documents.Commands.PageCommandHandlers(_session, _history, new NoPublisher());

        await Assert.ThrowsAsync<ScanTalon.Domain.DomainException>(() =>
            handlers.Handle(new ScanTalon.Application.Documents.Commands.DeletePagesCommand([a.Id, Guid.NewGuid()]), CancellationToken.None));
        Assert.Equal(3, Images.Count());

        _history.Begin();
        await handlers.Handle(new ScanTalon.Application.Documents.Commands.DeletePagesCommand([a.Id, c.Id]), CancellationToken.None);
        _history.Finish();
        Assert.Equal(["b.jpg"], Images);

        _history.Undo();
        Assert.Equal(["a.jpg", "b.jpg", "c.jpg"], Images);
    }

    [Fact]
    public void An_edit_during_a_scan_is_undone_together_with_the_scan()
    {
        var a = Add("a.jpg");
        _history.Begin(); // the scan starts
        _session.Document.Add(new ScannedPage(Guid.NewGuid(), "b.jpg", 300));
        Change(() => _session.Document.Rotate(a.Id, 90)); // the user turns a page meanwhile
        Assert.False(_history.Undo()); // not while the scan runs
        _session.Document.Add(new ScannedPage(Guid.NewGuid(), "c.jpg", 300));
        _history.Finish(); // the scan ends

        Assert.True(_history.Undo());
        Assert.Equal(["a.jpg"], Images);
        Assert.Equal(0, _session.Document.Get(a.Id).Rotation);

        Assert.True(_history.Redo());
        Assert.Equal(["a.jpg", "b.jpg", "c.jpg"], Images);
        Assert.Equal(90, _session.Document.Get(a.Id).Rotation);
    }

    /// <summary>A publisher that drops every notification.</summary>
    private sealed class NoPublisher : MediatR.IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : MediatR.INotification => Task.CompletedTask;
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
