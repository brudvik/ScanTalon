using ScanTalon.Application.Abstractions;

namespace ScanTalon.Application.Documents.Actions;

/// <summary>How an entry in <see cref="SaveActionLog"/> came about.</summary>
public enum SaveActionLogKind
{
    /// <summary>Run after a save.</summary>
    Run,

    /// <summary>Run with the test button.</summary>
    Test,

    /// <summary>Run again from the queue, from "Try again" or from the log.</summary>
    Retry,

    /// <summary>Could not reach its receiver and was put in the queue.</summary>
    Queued,

    /// <summary>Given up: no answer for a day, a refusal, or the action or the file gone.</summary>
    GivenUp,

    /// <summary>A step before saving that answered (or not).</summary>
    BeforeSave
}

/// <summary>One action run, as the log shows it.</summary>
/// <param name="Time">When.</param>
/// <param name="ActionName">The action's name.</param>
/// <param name="Document">The document, without its text (the log is kept small); for "Run again" and "Open file".</param>
/// <param name="Kind">How it came about.</param>
/// <param name="Succeeded">Whether it worked.</param>
/// <param name="Detail">What happened, or what went wrong.</param>
/// <param name="Link">Where the receiver put the document, when it said so.</param>
public sealed record SaveActionLogEntry(
    DateTimeOffset Time, string ActionName, SavedDocument Document, SaveActionLogKind Kind, bool Succeeded, string Detail, string? Link = null);

/// <summary>
/// The last actions run, newest first, kept on disk: so a user setting up an integration can see what was
/// sent, what the receiver answered and what went wrong, and run one again, without reading the log file.
/// </summary>
public sealed class SaveActionLog(ISaveActionLogStore store, TimeProvider clock)
{
    /// <summary>How many entries are kept; older ones fall off.</summary>
    public const int Capacity = 200;

    private readonly Lock _lock = new();
    private List<SaveActionLogEntry>? _entries;

    /// <summary>Raised (on the thread that added it) when an entry was added or the log was cleared, so an open log view can refresh.</summary>
    public event EventHandler? Changed;

    /// <summary>The entries, newest first.</summary>
    public IReadOnlyList<SaveActionLogEntry> Entries
    {
        get
        {
            lock (_lock) return Load().ToList();
        }
    }

    /// <summary>Adds an entry.</summary>
    public void Add(string actionName, SavedDocument document, SaveActionLogKind kind, bool succeeded, string detail, string? link = null)
    {
        lock (_lock)
        {
            var entries = Load();
            entries.Insert(0, new SaveActionLogEntry(clock.GetUtcNow(), actionName, document with { Text = "" }, kind, succeeded, detail, link));
            if (entries.Count > Capacity) entries.RemoveRange(Capacity, entries.Count - Capacity);
            store.Save(entries);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Empties the log.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            Load().Clear();
            store.Save([]);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private List<SaveActionLogEntry> Load() => _entries ??= store.Load().OrderByDescending(e => e.Time).ToList();
}
