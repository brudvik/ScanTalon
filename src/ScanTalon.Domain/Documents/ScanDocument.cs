namespace ScanTalon.Domain.Documents;

/// <summary>
/// The document being built: an ordered list of scanned pages that will become one PDF.
/// </summary>
/// <remarks>
/// <para>
/// Besides the pages, the document remembers a pending batch of duplex front sides. The scanner's
/// feeder is single-sided, so two-sided originals are scanned in two passes: first the fronts, then
/// the turned-over stack for the backs. Between the passes the fronts are already in the document
/// (so the user sees them) and <see cref="PendingDuplexFronts"/> records which pages still wait
/// for their back side.
/// </para>
/// <para>
/// The class is not thread safe; callers hold <c>IDocumentSession.Lock</c> while using it.
/// </para>
/// </remarks>
public sealed class ScanDocument
{
    private readonly List<ScannedPage> _pages = [];

    /// <summary>Ids of the fronts of the current duplex batch, in scan order; null when no batch is in progress.</summary>
    private List<Guid>? _pendingDuplexFronts;

    /// <summary>The pages in document order.</summary>
    public IReadOnlyList<ScannedPage> Pages => _pages;

    /// <summary>Front sides scanned in duplex mode that still wait for their back sides.</summary>
    public IReadOnlyList<Guid> PendingDuplexFronts => _pendingDuplexFronts ?? [];

    /// <summary>True between the two passes of a duplex scan.</summary>
    public bool IsAwaitingDuplexBacks => _pendingDuplexFronts is { Count: > 0 };

    /// <summary>Finds a page by id.</summary>
    /// <param name="id">The page's <see cref="ScannedPage.Id"/>.</param>
    /// <returns>The page.</returns>
    /// <exception cref="DomainException"><see cref="ErrorCode.PageNotFound"/> if the page was deleted meanwhile.</exception>
    public ScannedPage Get(Guid id) =>
        _pages.FirstOrDefault(p => p.Id == id) ?? throw new DomainException(ErrorCode.PageNotFound);

    /// <summary>Appends a page at the end of the document.</summary>
    /// <param name="page">The page; its image must already be in the page store.</param>
    public void Add(ScannedPage page) => _pages.Add(page);

    /// <summary>Replaces every page with <paramref name="pages"/>, as for undo; any duplex batch is forgotten.</summary>
    /// <param name="pages">The pages, in order; their images must be in the page store.</param>
    public void Restore(IReadOnlyList<ScannedPage> pages)
    {
        _pages.Clear();
        _pages.AddRange(pages);
        _pendingDuplexFronts = null;
    }

    /// <summary>Puts <paramref name="pages"/> in the place of the page <paramref name="id"/>, in order.</summary>
    /// <param name="id">The page to replace.</param>
    /// <param name="pages">The new pages; their images must already be in the page store.</param>
    /// <remarks>Used when one scan holds several items (photos cut apart). The old image is the caller's to delete.</remarks>
    /// <exception cref="DomainException"><see cref="ErrorCode.PageNotFound"/> if the page was deleted meanwhile.</exception>
    public void Replace(Guid id, IReadOnlyList<ScannedPage> pages)
    {
        var index = _pages.IndexOf(Get(id));
        _pages.RemoveAt(index);
        _pages.InsertRange(index, pages);
        _pendingDuplexFronts?.Remove(id);
    }

    /// <summary>Removes a page; also from a pending duplex batch, so no back side is merged in after it.</summary>
    /// <param name="id">The page to remove.</param>
    /// <remarks>The image file is not deleted; that is the caller's job (it owns the page store).</remarks>
    /// <exception cref="DomainException"><see cref="ErrorCode.PageNotFound"/> if the page was deleted meanwhile.</exception>
    public void Remove(Guid id)
    {
        _pages.Remove(Get(id));
        _pendingDuplexFronts?.Remove(id);
    }

    /// <summary>Moves a page to <paramref name="newIndex"/> (clamped to the valid range).</summary>
    /// <param name="id">The page to move.</param>
    /// <param name="newIndex">Zero-based position the page should have after the move.</param>
    /// <exception cref="DomainException"><see cref="ErrorCode.PageNotFound"/> if the page was deleted meanwhile.</exception>
    public void Move(Guid id, int newIndex)
    {
        var page = Get(id);
        _pages.Remove(page);
        _pages.Insert(Math.Clamp(newIndex, 0, _pages.Count), page);
    }

    /// <summary>Turns one page by a multiple of 90°.</summary>
    /// <param name="id">The page to turn.</param>
    /// <param name="degrees">Clockwise degrees; negative turns counter-clockwise.</param>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.PageNotFound"/> if the page was deleted meanwhile, or
    /// <see cref="ErrorCode.RotationNotRightAngle"/> unless <paramref name="degrees"/> is a multiple of 90.
    /// </exception>
    public void Rotate(Guid id, int degrees) => Get(id).Rotate(degrees);

    /// <summary>Turns every page by a multiple of 90° (for a stack that was fed sideways).</summary>
    /// <param name="degrees">Clockwise degrees; negative turns counter-clockwise.</param>
    /// <exception cref="DomainException"><see cref="ErrorCode.RotationNotRightAngle"/> unless <paramref name="degrees"/> is a multiple of 90.</exception>
    public void RotateAll(int degrees)
    {
        foreach (var page in _pages) page.Rotate(degrees);
    }

    /// <summary>Empties the document and forgets any pending duplex batch.</summary>
    /// <returns>The removed pages, so the caller can delete their image files.</returns>
    public IReadOnlyList<ScannedPage> Clear()
    {
        var removed = _pages.ToList();
        _pages.Clear();
        _pendingDuplexFronts = null;
        return removed;
    }

    /// <summary>Starts a new batch of duplex front sides; any earlier unfinished batch is forgotten.</summary>
    public void StartDuplexFronts() => _pendingDuplexFronts = [];

    /// <summary>Adds a front side and remembers it so its back side can be merged in later.</summary>
    /// <param name="front">The front side, in the order the feeder delivered it.</param>
    /// <exception cref="DomainException"><see cref="ErrorCode.DuplexNotStarted"/> without <see cref="StartDuplexFronts"/>.</exception>
    public void AddDuplexFront(ScannedPage front)
    {
        if (_pendingDuplexFronts is null) throw new DomainException(ErrorCode.DuplexNotStarted);
        _pages.Add(front);
        _pendingDuplexFronts.Add(front.Id);
    }

    /// <summary>Gives up waiting for back sides; the fronts stay in the document as single-sided pages.</summary>
    public void CancelDuplex() => _pendingDuplexFronts = null;

    /// <summary>
    /// Merges back sides into the document, each right after its front side, and ends the duplex batch.
    /// </summary>
    /// <remarks>
    /// <para>
    /// After the stack is turned over, the feeder scans the last sheet first, so
    /// <paramref name="backsInScanOrder"/> is reversed relative to the fronts (unless
    /// <paramref name="backsAreReversed"/> is false).
    /// </para>
    /// <para>
    /// Fronts the user deleted between the passes are skipped. If the counts still differ (a sheet
    /// was double-fed, or one was added), every scanned page is kept: pairs are merged as far as they
    /// go and the extra backs are appended at the end, and the mismatch is returned so the user can
    /// check the order. Throwing scans away would be worse than an imperfect order.
    /// </para>
    /// </remarks>
    /// <param name="backsInScanOrder">The back sides as the scanner delivered them.</param>
    /// <param name="backsAreReversed">True when the stack was turned so the last sheet is scanned first (the normal case).</param>
    /// <param name="rotateBacks180">True when the stack was turned over its short edge, which leaves the backs upside down.</param>
    /// <returns>The mismatch when the number of fronts and backs differed, otherwise null.</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.ScanFrontsFirst"/> without pending fronts, or
    /// <see cref="ErrorCode.NoBacksScanned"/> when <paramref name="backsInScanOrder"/> is empty.
    /// </exception>
    public DuplexMismatch? MergeDuplexBacks(IReadOnlyList<ScannedPage> backsInScanOrder, bool backsAreReversed = true, bool rotateBacks180 = false)
    {
        if (!IsAwaitingDuplexBacks) throw new DomainException(ErrorCode.ScanFrontsFirst);
        if (backsInScanOrder.Count == 0) throw new DomainException(ErrorCode.NoBacksScanned);

        var fronts = _pendingDuplexFronts!.Where(id => _pages.Any(p => p.Id == id)).ToList();
        var backs = backsAreReversed ? backsInScanOrder.Reverse().ToList() : backsInScanOrder.ToList();
        if (rotateBacks180)
        {
            foreach (var back in backs) back.Rotate(180);
        }

        var pairs = Math.Min(fronts.Count, backs.Count);
        // Insert from the last pair backwards so the indices of earlier fronts stay valid.
        for (var i = pairs - 1; i >= 0; i--)
        {
            var frontIndex = _pages.FindIndex(p => p.Id == fronts[i]);
            _pages.Insert(frontIndex + 1, backs[i]);
        }

        DuplexMismatch? mismatch = null;
        if (backs.Count != fronts.Count)
        {
            _pages.AddRange(backs.Skip(pairs));
            mismatch = new DuplexMismatch(fronts.Count, backs.Count);
        }

        _pendingDuplexFronts = null;
        return mismatch;
    }
}

/// <summary>The number of front and back sides of a duplex scan differed, so the page order should be checked.</summary>
/// <param name="Fronts">Front sides still in the document when the backs were merged.</param>
/// <param name="Backs">Back sides scanned.</param>
public sealed record DuplexMismatch(int Fronts, int Backs);
