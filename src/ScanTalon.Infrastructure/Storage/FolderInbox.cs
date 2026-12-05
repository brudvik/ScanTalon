using System.Collections.Concurrent;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Inbox;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Storage;

/// <summary>
/// Watches a folder with <see cref="FileSystemWatcher"/>, waits until each new file is completely written,
/// and hands the files over one at a time; afterwards it moves the original out of the way.
/// </summary>
/// <remarks>
/// <para>
/// A scanner writes to a shared folder over the network, slowly and sometimes under a temporary name: a
/// file is only handed over when no one else has it open and its size and time have stayed the same for
/// <see cref="_settle"/>. The watcher's events are only a hint; a look through the folder every minute
/// catches what a watcher on a network share may miss, and what arrived while ScanTalon was closed.
/// </para>
/// <para>
/// The original is moved, not deleted: to "Imported" once saved, as a backup the user can clear, or to
/// "Failed" when it cannot be read. A file that is kept stays known for as long as the watch runs, so it
/// is not tried again and again.
/// </para>
/// </remarks>
internal sealed class FolderInbox(IFileImporter importer, ILogger<FolderInbox> logger) : IFolderInbox
{
    /// <summary>How long a file must stay unchanged before it counts as written.</summary>
    private TimeSpan _settle = TimeSpan.FromSeconds(2);

    /// <summary>How often the folder is looked through, besides the watcher's events.</summary>
    private TimeSpan _sweepEvery = TimeSpan.FromMinutes(1);

    /// <summary>Shorter waits, for the tests.</summary>
    internal FolderInbox(IFileImporter importer, ILogger<FolderInbox> logger, TimeSpan settle, TimeSpan sweepEvery) : this(importer, logger)
    {
        _settle = settle;
        _sweepEvery = sweepEvery;
    }

    /// <inheritdoc />
    public IDisposable Watch(string folder, Func<InboxFile, CancellationToken, Task<InboxOutcome>> arrived) =>
        new Watching(this, Path.GetFullPath(folder), arrived);

    /// <summary>One running watch: the watcher, the sweeps, and the files known so far.</summary>
    private sealed class Watching : IDisposable
    {
        private readonly FolderInbox _owner;
        private readonly string _folder;
        private readonly Func<InboxFile, CancellationToken, Task<InboxOutcome>> _arrived;
        private readonly FileSystemWatcher _watcher;
        private readonly CancellationTokenSource _stop = new();

        /// <summary>Files seen in this watch, so each is handled once.</summary>
        private readonly ConcurrentDictionary<string, byte> _known = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>One file at a time is handed over, in the order they are ready.</summary>
        private readonly SemaphoreSlim _oneAtATime = new(1, 1);

        /// <summary>Starts the watcher and the sweeps; the first sweep hands over what is already in the folder.</summary>
        public Watching(FolderInbox owner, string folder, Func<InboxFile, CancellationToken, Task<InboxOutcome>> arrived)
        {
            (_owner, _folder, _arrived) = (owner, folder, arrived);
            _watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite };
            _watcher.Created += (_, e) => Consider(e.FullPath);
            _watcher.Renamed += (_, e) => Consider(e.FullPath);
            // Too many changes at once, or the share went away: a look through the folder catches up.
            _watcher.Error += (_, e) => { owner.Log(e.GetException()); Sweep(); };
            _watcher.EnableRaisingEvents = true;
            _ = SweepLoopAsync();
        }

        /// <summary>Looks through the folder now and then every <see cref="_sweepEvery"/>.</summary>
        private async Task SweepLoopAsync()
        {
            try
            {
                while (true)
                {
                    Sweep();
                    await Task.Delay(_owner._sweepEvery, _stop.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // Stopped.
            }
        }

        private void Sweep()
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(_folder, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1 }))
                    Consider(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The share is away for a moment; the next sweep tries again.
                _owner.Log(ex);
            }
        }

        /// <summary>A file to handle unless it is ignored or already known.</summary>
        private void Consider(string path)
        {
            if (_stop.IsCancellationRequested) return;
            var relative = Path.GetRelativePath(_folder, path);
            if (InboxPaths.IsIgnored(relative) || !_owner._importer.CanImport(path) || !_known.TryAdd(path, 0)) return;
            _ = HandleAsync(path, InboxPaths.SubfolderOf(relative));
        }

        private async Task HandleAsync(string path, string? subfolder)
        {
            try
            {
                if (!await WaitUntilWrittenAsync(path, _stop.Token)) return;
                await _oneAtATime.WaitAsync(_stop.Token);
                try
                {
                    if (!File.Exists(path)) return;
                    var outcome = await _arrived(new InboxFile(path, subfolder), _stop.Token);
                    if (outcome != InboxOutcome.Kept)
                        MoveAside(path, outcome == InboxOutcome.Imported ? InboxPaths.ImportedFolder : InboxPaths.FailedFolder);
                }
                finally
                {
                    _oneAtATime.Release();
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                // Stopped: the file stays, and is handled when watching starts again.
            }
            catch (Exception ex)
            {
                // Never let one file stop the watch; it stays known, so it is not tried again in this run.
                _owner._logger.LogWarning(ex, "Could not bring in {File} from the watched folder", path);
            }
        }

        /// <summary>
        /// Waits until the file is complete: no one else has it open, and its size and time have not changed
        /// for a while. False when it went away (a temporary file that was renamed, for instance).
        /// </summary>
        private async Task<bool> WaitUntilWrittenAsync(string path, CancellationToken ct)
        {
            (long Size, DateTime Time)? last = null;
            var stableSince = DateTime.UtcNow;
            while (true)
            {
                var info = new FileInfo(path);
                if (!info.Exists) return false;
                var now = (info.Length, info.LastWriteTimeUtc);
                if (now != last) (last, stableSince) = (now, DateTime.UtcNow);
                else if (info.Length > 0 && DateTime.UtcNow - stableSince >= _owner._settle && NotInUse(path)) return true;
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(500, _owner._settle.TotalMilliseconds)), ct);
            }
        }

        private static bool NotInUse(string path)
        {
            try
            {
                using var _ = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }

        /// <summary>Moves the original into a subfolder of the watched folder, under a free name.</summary>
        private void MoveAside(string path, string subfolder)
        {
            try
            {
                var target = Path.Combine(_folder, subfolder);
                Directory.CreateDirectory(target);
                var name = Path.GetFileNameWithoutExtension(path);
                var extension = Path.GetExtension(path);
                var destination = Path.Combine(target, name + extension);
                for (var n = 2; File.Exists(destination); n++) destination = Path.Combine(target, $"{name} ({n}){extension}");
                File.Move(path, destination);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // It stays where it is, and known, so it is not brought in twice in this run.
                _owner._logger.LogWarning(ex, "Could not move {File} to {Folder}", path, subfolder);
            }
        }

        /// <summary>Stops watching; files waiting to be handed over stay in the folder.</summary>
        public void Dispose()
        {
            _stop.Cancel();
            _watcher.Dispose();
        }
    }

    private void Log(Exception ex) => _logger.LogInformation(ex, "Watching the folder had a hiccup; looking through it again");

    private readonly IFileImporter _importer = importer;
    private readonly ILogger<FolderInbox> _logger = logger;
}
