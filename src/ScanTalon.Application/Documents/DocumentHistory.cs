using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Documents;

/// <summary>Marks a command that changes the document's pages, so it can be undone (see <see cref="DocumentHistory"/>).</summary>
public interface IChangesDocument;

/// <summary>
/// Undo and redo for the document: the pages as they were before each change, and the image files
/// those states still need.
/// </summary>
/// <remarks>
/// <para>
/// A state is the list of pages with their image, resolution and rotation. Pages are small, so whole
/// states are kept rather than inverse operations, which keeps every command undoable without
/// knowing how to reverse it, including scans, imports and photos cut apart.
/// </para>
/// <para>
/// Images of deleted or replaced pages are handed to <see cref="Release"/> instead of being deleted, and
/// are only deleted once no kept state uses them any more. Not available while a duplex scan waits
/// for its backs: undoing then would break the pairing of fronts and backs.
/// </para>
/// </remarks>
internal sealed class DocumentHistory(IDocumentSession session, IPageStore store)
{
    /// <summary>How many changes can be undone; older states are forgotten, and their images deleted.</summary>
    internal const int Depth = 30;

    /// <summary>A page as it was.</summary>
    private sealed record PageState(Guid Id, string ImagePath, int Resolution, int Rotation);

    private readonly LinkedList<IReadOnlyList<PageState>> _undo = new();
    private readonly Stack<IReadOnlyList<PageState>> _redo = new();
    private readonly HashSet<string> _released = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when there is a change to undo.</summary>
    public bool CanUndo
    {
        get { lock (session.Lock) return _undo.Count > 0 && !session.Document.IsAwaitingDuplexBacks; }
    }

    /// <summary>True when there is an undone change to do again.</summary>
    public bool CanRedo
    {
        get { lock (session.Lock) return _redo.Count > 0 && !session.Document.IsAwaitingDuplexBacks; }
    }

    /// <summary>Remembers the pages before a change; <see cref="Finish"/> forgets them again if nothing changed.</summary>
    /// <returns>The state, to pass to <see cref="Finish"/>.</returns>
    public object Begin()
    {
        lock (session.Lock)
        {
            var state = Capture();
            _undo.AddLast(state);
            return state;
        }
    }

    /// <summary>
    /// Ends a change started with <see cref="Begin"/>: drops the state when the pages are as they were,
    /// otherwise forgets the redo states (a new change starts a new branch) and the oldest state beyond <see cref="Depth"/>.
    /// </summary>
    /// <param name="begun">What <see cref="Begin"/> returned.</param>
    public void Finish(object begun)
    {
        lock (session.Lock)
        {
            var state = (IReadOnlyList<PageState>)begun;
            if (state.SequenceEqual(Capture()))
            {
                _undo.Remove(state);
                return;
            }
            _redo.Clear();
            while (_undo.Count > Depth) _undo.RemoveFirst();
            Purge();
        }
    }

    /// <summary>Puts the pages back as they were before the last change.</summary>
    /// <returns>False when there was nothing to undo.</returns>
    public bool Undo() => Step(fromUndo: true);

    /// <summary>Does the last undone change again.</summary>
    /// <returns>False when there was nothing to redo.</returns>
    public bool Redo() => Step(fromUndo: false);

    /// <summary>Deletes an image the document no longer uses, unless a kept state still needs it.</summary>
    /// <param name="imagePath">The image of a deleted or replaced page.</param>
    public void Release(string imagePath)
    {
        lock (session.Lock)
        {
            if (IsKept(imagePath)) _released.Add(imagePath);
            else store.Delete(imagePath);
        }
    }

    private bool Step(bool fromUndo)
    {
        lock (session.Lock)
        {
            if (session.Document.IsAwaitingDuplexBacks) return false;
            if (fromUndo ? _undo.Count == 0 : _redo.Count == 0) return false;

            var current = Capture();
            IReadOnlyList<PageState> target;
            if (fromUndo)
            {
                target = _undo.Last!.Value;
                _undo.RemoveLast();
                _redo.Push(current);
            }
            else
            {
                target = _redo.Pop();
                _undo.AddLast(current);
            }
            session.Document.Restore(target.Select(p => new ScannedPage(p.Id, p.ImagePath, p.Resolution, p.Rotation)).ToList());
            // Images the document no longer shows are kept for the other direction, and deleted once that is gone.
            foreach (var page in current) _released.Add(page.ImagePath);
            Purge();
            return true;
        }
    }

    private IReadOnlyList<PageState> Capture() =>
        session.Document.Pages.Select(p => new PageState(p.Id, p.ImagePath, p.Resolution, p.Rotation)).ToList();

    private bool IsKept(string path) =>
        _undo.Concat(_redo).Any(state => state.Any(p => string.Equals(p.ImagePath, path, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Deletes released images that neither a kept state nor the document uses any more.</summary>
    private void Purge()
    {
        var inUse = session.Document.Pages.Select(p => p.ImagePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in _released.Where(p => !inUse.Contains(p) && !IsKept(p)).ToList())
        {
            store.Delete(path);
            _released.Remove(path);
        }
    }
}
