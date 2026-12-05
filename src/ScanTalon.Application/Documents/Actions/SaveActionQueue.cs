using ScanTalon.Application.Abstractions;

namespace ScanTalon.Application.Documents.Actions;

/// <summary>An action after saving that could not reach its receiver, waiting to be tried again.</summary>
/// <param name="Id">Tells the waiting actions apart.</param>
/// <param name="ActionName">
/// The action, by name: the action as it is set up when it is tried again is used, so a corrected address
/// or token applies; an action removed or turned off meanwhile is not tried again.
/// </param>
/// <param name="Document">The saved document, as the action got it.</param>
/// <param name="Attempts">How many times it was tried, the first time included.</param>
/// <param name="Queued">When it failed the first time.</param>
/// <param name="NextAttempt">When it is tried again.</param>
/// <param name="LastError">What went wrong the last time.</param>
public sealed record QueuedSaveAction(
    Guid Id, string ActionName, SavedDocument Document, int Attempts, DateTimeOffset Queued, DateTimeOffset NextAttempt, string LastError);

/// <summary>
/// The actions waiting to be tried again: kept on disk, so a waiting upload survives closing ScanTalon
/// or restarting Windows, and tried again after a growing wait until they work or it is time to give up.
/// </summary>
/// <remarks>
/// <para>
/// Only failures that may pass go here: no network, a server that is down or busy, a network folder
/// that is gone. A receiver that refuses (a wrong token, a program that fails) is told to the user at once,
/// as trying again would fail the same way.
/// </para>
/// <para>
/// The waits are 1, 5 and 15 minutes, then an hour between tries. After <see cref="GiveUpAfter"/> the
/// action is given up and the user told, so a receiver that is gone for good does not keep a document
/// waiting without anyone knowing.
/// </para>
/// </remarks>
public sealed class SaveActionQueue(ISaveActionQueueStore store, TimeProvider clock)
{
    /// <summary>How long a document waits at most before the action is given up.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromHours(24);

    private static readonly TimeSpan[] Waits = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<QueuedSaveAction>? _items;

    /// <summary>Held while the waiting actions are tried, so two rounds (the timer and "Try now") never run the same one twice.</summary>
    internal SemaphoreSlim RetryLock { get; } = new(1, 1);

    /// <summary>The current time, for the handlers.</summary>
    internal DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>The waiting actions, the oldest first.</summary>
    public Task<IReadOnlyList<QueuedSaveAction>> ItemsAsync() => WithItems(items => (IReadOnlyList<QueuedSaveAction>)items.ToList());

    /// <summary>Puts a failed action in the queue, to be tried again after the first wait.</summary>
    internal Task AddAsync(string actionName, SavedDocument document, string error) => WithItems(items =>
    {
        var now = Now;
        items.Add(new QueuedSaveAction(Guid.NewGuid(), actionName, document, 1, now, now + Waits[0], error));
        return true;
    }, save: true);

    /// <summary>Records another failed try: waits longer before the next.</summary>
    internal Task PostponeAsync(Guid id, string error) => WithItems(items =>
    {
        var index = items.FindIndex(i => i.Id == id);
        if (index < 0) return false;
        var item = items[index];
        items[index] = item with { Attempts = item.Attempts + 1, NextAttempt = Now + Waits[Math.Min(item.Attempts, Waits.Length - 1)], LastError = error };
        return true;
    }, save: true);

    /// <summary>Takes actions out of the queue: done, given up, or removed by the user; null removes them all.</summary>
    public Task RemoveAsync(IReadOnlyCollection<Guid>? ids) => WithItems(items => items.RemoveAll(i => ids is null || ids.Contains(i.Id)), save: true);

    /// <summary>Makes every waiting action due now (the network came back, or the user pressed "Try now").</summary>
    internal Task MakeDueAsync() => WithItems(items =>
    {
        for (var i = 0; i < items.Count; i++) items[i] = items[i] with { NextAttempt = Now };
        return items.Count;
    }, save: true);

    /// <summary>Whether <paramref name="item"/> has waited long enough to be given up.</summary>
    internal bool IsTooOld(QueuedSaveAction item) => Now - item.Queued >= GiveUpAfter;

    private async Task<T> WithItems<T>(Func<List<QueuedSaveAction>, T> work, bool save = false)
    {
        await _gate.WaitAsync();
        try
        {
            _items ??= store.Load().OrderBy(i => i.Queued).ToList();
            var result = work(_items);
            if (save) store.Save(_items);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }
}
