namespace ScanTalon.Domain.Documents;

/// <summary>
/// The document being built: an ordered list of scanned pages.
/// Also remembers a pending batch of duplex front sides waiting for their backs.
/// </summary>
public sealed class ScanDocument
{
    private readonly List<ScannedPage> _pages = [];
    private List<Guid>? _pendingDuplexFronts;

    public IReadOnlyList<ScannedPage> Pages => _pages;

    /// <summary>Front sides scanned in duplex mode that still wait for their back sides.</summary>
    public IReadOnlyList<Guid> PendingDuplexFronts => _pendingDuplexFronts ?? [];

    public bool IsAwaitingDuplexBacks => _pendingDuplexFronts is { Count: > 0 };

    public ScannedPage Get(Guid id) =>
        _pages.FirstOrDefault(p => p.Id == id) ?? throw new DomainException("Siden finnes ikke lenger.");

    public void Add(ScannedPage page) => _pages.Add(page);

    public void Remove(Guid id)
    {
        _pages.Remove(Get(id));
        _pendingDuplexFronts?.Remove(id);
    }

    public void Move(Guid id, int newIndex)
    {
        var page = Get(id);
        _pages.Remove(page);
        _pages.Insert(Math.Clamp(newIndex, 0, _pages.Count), page);
    }

    public void Rotate(Guid id, int degrees) => Get(id).Rotate(degrees);

    public void RotateAll(int degrees)
    {
        foreach (var page in _pages) page.Rotate(degrees);
    }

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
    public void AddDuplexFront(ScannedPage front)
    {
        if (_pendingDuplexFronts is null) throw new DomainException("Ingen tosidig skanning er startet.");
        _pages.Add(front);
        _pendingDuplexFronts.Add(front.Id);
    }

    public void CancelDuplex() => _pendingDuplexFronts = null;

    /// <summary>
    /// Merges back sides into the document after their front sides.
    /// <para>
    /// After the stack is turned over, the feeder scans the last sheet first,
    /// so <paramref name="backsInScanOrder"/> is reversed relative to the fronts
    /// (unless <paramref name="backsAreReversed"/> is false).
    /// </para>
    /// </summary>
    /// <returns>A warning for the user when the counts did not match, otherwise null.</returns>
    public string? MergeDuplexBacks(IReadOnlyList<ScannedPage> backsInScanOrder, bool backsAreReversed = true, bool rotateBacks180 = false)
    {
        if (!IsAwaitingDuplexBacks) throw new DomainException("Skann forsidene først.");
        if (backsInScanOrder.Count == 0) throw new DomainException("Ingen baksider ble skannet.");

        var fronts = _pendingDuplexFronts!.Where(id => _pages.Any(p => p.Id == id)).ToList();
        var backs = backsAreReversed ? backsInScanOrder.Reverse().ToList() : backsInScanOrder.ToList();
        if (rotateBacks180)
        {
            foreach (var back in backs) back.Rotate(180);
        }

        var pairs = Math.Min(fronts.Count, backs.Count);
        // Insert from the last pair backwards so earlier indices stay valid.
        for (var i = pairs - 1; i >= 0; i--)
        {
            var frontIndex = _pages.FindIndex(p => p.Id == fronts[i]);
            _pages.Insert(frontIndex + 1, backs[i]);
        }

        string? warning = null;
        if (backs.Count != fronts.Count)
        {
            // Never throw scans away: extra backs go to the end of the document.
            var extra = backs.Skip(pairs).ToList();
            _pages.AddRange(extra);
            warning = $"Antall forsider ({fronts.Count}) og baksider ({backs.Count}) var ulikt. " +
                      "Kontroller rekkefølgen på sidene.";
        }

        _pendingDuplexFronts = null;
        return warning;
    }
}
