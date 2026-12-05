using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace ScanTalon.Tests.Application;

/// <summary>
/// The queue of actions whose receiver could not be reached: only failures that may pass are queued, the
/// waits grow, a receiver that comes back gets the document, and after a day (or a refusal) it gives up.
/// </summary>
public sealed class SaveActionQueueTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-queue-").FullName;
    private readonly Clock _clock = new();
    private readonly MemoryStore _store = new();
    private readonly Runner _runner = new();
    private readonly SaveActionQueue _queue;
    private readonly SaveActionLog _log = new(new MemoryLog(), TimeProvider.System);
    private readonly SaveAction _action = new("Paperless", SaveActionKind.Http, "http://paperless.local/");

    public SaveActionQueueTests() => _queue = new SaveActionQueue(_store, _clock);

    private SavedDocument Saved()
    {
        var file = Path.Combine(_folder, "invoice.pdf");
        File.WriteAllText(file, "%PDF");
        return new SavedDocument([file], DocumentInsights.None with { Sender = "Example AS", Amount = 10m }, null, 1, SaveSource.Panel);
    }

    private Task<IReadOnlyList<SaveActionOutcome>> Save(SaveAction? action = null) =>
        new RunSaveActionsHandler(_runner, _queue, _log, NullLogger<RunSaveActionsHandler>.Instance)
            .Handle(new RunSaveActionsCommand([action ?? _action], Saved()), CancellationToken.None);

    private Task<QueueRoundResult> Retry(bool allNow = false, SaveAction? action = null) =>
        new RetrySaveActionsHandler(_queue, _runner, _log, NullLogger<RetrySaveActionsHandler>.Instance)
            .Handle(new RetrySaveActionsCommand(action is null ? [_action] : [action], allNow), CancellationToken.None);

    [Fact]
    public async Task Only_a_receiver_that_cannot_be_reached_is_queued_not_one_that_refuses()
    {
        _runner.Next = ErrorCode.SaveActionUnavailable;
        Assert.True((await Save()).Single().Queued);
        _runner.Next = ErrorCode.SaveActionFailed;
        Assert.False((await Save()).Single().Queued);
        Assert.Single(await _queue.ItemsAsync());
    }

    [Fact]
    public async Task The_waits_grow_and_the_document_is_sent_when_the_receiver_is_back()
    {
        _runner.Next = ErrorCode.SaveActionUnavailable;
        await Save();
        Assert.Equal(0, (await Retry()).Sent); // not due yet: not even tried
        Assert.Equal(1, _runner.Calls);

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(1, (await Retry()).Waiting);
        var second = (await _queue.ItemsAsync()).Single();
        Assert.Equal(2, second.Attempts);
        Assert.Equal(TimeSpan.FromMinutes(5), second.NextAttempt - _clock.GetUtcNow());

        _runner.Next = null;
        _clock.Advance(TimeSpan.FromMinutes(5));
        var round = await Retry();
        Assert.Equal((1, 0), (round.Sent, round.Waiting));
        Assert.Empty(_store.Items);
    }

    [Fact]
    public async Task Try_now_ignores_the_wait()
    {
        _runner.Next = ErrorCode.SaveActionUnavailable;
        await Save();
        _runner.Next = null;
        Assert.Equal(1, (await Retry(allNow: true)).Sent);
    }

    [Fact]
    public async Task After_a_day_without_an_answer_it_gives_up_and_says_why()
    {
        _runner.Next = ErrorCode.SaveActionUnavailable;
        await Save();
        _clock.Advance(SaveActionQueue.GiveUpAfter);
        var round = await Retry();
        Assert.Equal(GiveUpReason.TooOld, round.GivenUp.Single().Reason);
        Assert.Equal(0, round.Waiting);
    }

    [Fact]
    public async Task A_refusal_a_removed_action_or_a_moved_file_ends_the_waiting_at_once()
    {
        _runner.Next = ErrorCode.SaveActionUnavailable;
        await Save();
        _runner.Next = ErrorCode.SaveActionFailed;
        Assert.Equal(GiveUpReason.Refused, (await Retry(allNow: true)).GivenUp.Single().Reason);

        _runner.Next = ErrorCode.SaveActionUnavailable;
        await Save();
        Assert.Equal(GiveUpReason.ActionGone, (await Retry(allNow: true, _action with { Enabled = false })).GivenUp.Single().Reason);

        await Save();
        File.Delete(Path.Combine(_folder, "invoice.pdf"));
        Assert.Equal(GiveUpReason.FileGone, (await Retry(allNow: true)).GivenUp.Single().Reason);
    }

    [Fact]
    public async Task The_queue_survives_a_restart_without_keeping_any_token()
    {
        var path = Path.Combine(_folder, "queue", "action-queue.json");
        var store = new SaveActionQueueStore(path, NullLogger<SaveActionQueueStore>.Instance);
        var queue = new SaveActionQueue(store, _clock);
        _runner.Next = ErrorCode.SaveActionUnavailable;
        await new RunSaveActionsHandler(_runner, queue, _log, NullLogger<RunSaveActionsHandler>.Instance).Handle(
            new RunSaveActionsCommand([_action with { Headers = "Authorization: Token secret" }], Saved()), CancellationToken.None);

        Assert.DoesNotContain("secret", File.ReadAllText(path));
        var loaded = new SaveActionQueue(new SaveActionQueueStore(path, NullLogger<SaveActionQueueStore>.Instance), _clock);
        var item = (await loaded.ItemsAsync()).Single();
        Assert.Equal(("Paperless", "Example AS", 10m, SaveSource.Panel), (item.ActionName, item.Document.Insights.Sender, item.Document.Insights.Amount, item.Document.Source));

        await loaded.RemoveAsync(null);
        Assert.False(File.Exists(path));
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Fails with <see cref="Next"/>, or works when it is null.</summary>
    private sealed class Runner : ISaveActionRunner
    {
        public ErrorCode? Next { get; set; }

        public int Calls { get; private set; }

        public Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken)
        {
            Calls++;
            return Next is { } code ? throw new DomainException(code, action.Name, "no answer") : Task.FromResult(new SaveActionResult("ok"));
        }

        public Task<string> AskAsync(SaveAction action, string json, SavedDocument document, CancellationToken cancellationToken) => Task.FromResult("{}");
    }

    private sealed class MemoryLog : ISaveActionLogStore
    {
        public IReadOnlyList<SaveActionLogEntry> Load() => [];

        public void Save(IReadOnlyList<SaveActionLogEntry> entries)
        {
        }
    }

    private sealed class MemoryStore : ISaveActionQueueStore
    {
        public List<QueuedSaveAction> Items { get; private set; } = [];

        public IReadOnlyList<QueuedSaveAction> Load() => Items;

        public void Save(IReadOnlyList<QueuedSaveAction> items) => Items = items.ToList();
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
