using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Inbox;
using ScanTalon.Infrastructure.Storage;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// The watched folder on a real temporary folder: files are handed over once written, one at a time, and
/// the originals are moved aside by outcome.
/// </summary>
public sealed class FolderInboxTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-inbox-").FullName;

    /// <summary>Takes pictures and PDFs, judged by the extension, as the real importer does.</summary>
    private sealed class ByExtension : IFileImporter
    {
        public bool CanImport(string path) => Path.GetExtension(path) is ".pdf" or ".jpg";

        public Task<IReadOnlyList<ImportedImage>> ImportAsync(string path, Func<string> newPath, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private FolderInbox NewInbox() =>
        new(new ByExtension(), NullLogger<FolderInbox>.Instance, settle: TimeSpan.FromMilliseconds(200), sweepEvery: TimeSpan.FromMilliseconds(300));

    [Fact]
    public async Task Files_already_there_and_new_ones_are_handed_over_and_moved_by_outcome()
    {
        File.WriteAllText(Path.Combine(_folder, "waiting.pdf"), "pdf");
        Directory.CreateDirectory(Path.Combine(_folder, "Receipt"));
        var handed = new ConcurrentQueue<InboxFile>();
        var done = new TaskCompletionSource();

        using (NewInbox().Watch(_folder, (file, _) =>
        {
            handed.Enqueue(file);
            if (handed.Count == 3) done.TrySetResult();
            return Task.FromResult(Path.GetFileName(file.Path) == "broken.jpg" ? InboxOutcome.Failed : InboxOutcome.Imported);
        }))
        {
            File.WriteAllText(Path.Combine(_folder, "Receipt", "new.pdf"), "pdf");
            File.WriteAllText(Path.Combine(_folder, "broken.jpg"), "jpg");
            File.WriteAllText(Path.Combine(_folder, "notes.txt"), "not a scan");
            await done.Task.WaitAsync(Wait);
            await Task.Delay(300); // let the last move finish
        }

        Assert.Equal(3, handed.Count);
        Assert.Contains(handed, f => f.Subfolder == "Receipt" && f.Path.EndsWith("new.pdf", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(_folder, InboxPaths.ImportedFolder, "waiting.pdf")));
        Assert.True(File.Exists(Path.Combine(_folder, InboxPaths.ImportedFolder, "new.pdf")));
        Assert.True(File.Exists(Path.Combine(_folder, InboxPaths.FailedFolder, "broken.jpg")));
        Assert.True(File.Exists(Path.Combine(_folder, "notes.txt")));
    }

    [Fact]
    public async Task A_file_still_being_written_waits_until_it_is_closed()
    {
        var path = Path.Combine(_folder, "slow.pdf");
        var handed = new TaskCompletionSource<long>();
        using var watch = NewInbox().Watch(_folder, (file, _) =>
        {
            handed.TrySetResult(new FileInfo(file.Path).Length);
            return Task.FromResult(InboxOutcome.Kept);
        });

        await using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        {
            await stream.WriteAsync(new byte[10]);
            await stream.FlushAsync();
            await Task.Delay(800); // longer than the settle time: only the open handle holds it back
            Assert.False(handed.Task.IsCompleted);
            await stream.WriteAsync(new byte[10]);
        }

        Assert.Equal(20, await handed.Task.WaitAsync(Wait));
        Assert.True(File.Exists(path)); // kept where it is
    }

    [Fact]
    public async Task Files_are_handed_over_one_at_a_time()
    {
        var running = 0;
        var most = 0;
        var count = 0;
        var done = new TaskCompletionSource();
        using (NewInbox().Watch(_folder, async (_, ct) =>
        {
            most = Math.Max(most, Interlocked.Increment(ref running));
            await Task.Delay(100, ct);
            Interlocked.Decrement(ref running);
            if (Interlocked.Increment(ref count) == 3) done.TrySetResult();
            return InboxOutcome.Imported;
        }))
        {
            for (var i = 0; i < 3; i++) File.WriteAllText(Path.Combine(_folder, $"page{i}.pdf"), "pdf");
            await done.Task.WaitAsync(Wait);
        }
        Assert.Equal(1, most);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A watcher may still hold the folder for a moment; the temp folder is cleaned up by Windows.
        }
    }
}
