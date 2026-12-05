using System.Threading;

namespace ScanTalon.App.Services;

/// <summary>
/// Keeps one ScanTalon per Windows user session. A second start, e.g. from the Start menu while ScanTalon
/// runs in the background, tells the first one to show its window, and ends.
/// </summary>
/// <remarks>
/// Two copies would fight over Ctrl+Alt+S and put the computer on the scanner's panel twice. The names
/// are "Local\", so each signed-in user has their own ScanTalon on a shared computer.
/// </remarks>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\ScanTalon.Instance";
    private const string ShowName = @"Local\ScanTalon.Show";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private readonly RegisteredWaitHandle? _wait;

    /// <summary>Claims the session; <see cref="IsFirst"/> says whether another ScanTalon had it.</summary>
    /// <param name="showWanted">Called (on a pool thread) when a later start asks this one to show its window.</param>
    public SingleInstance(Action showWanted)
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var created);
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
        IsFirst = created;
        if (created) _wait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => showWanted(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>True when this is the only ScanTalon in the session.</summary>
    public bool IsFirst { get; }

    /// <summary>Asks the ScanTalon that runs already to show its window.</summary>
    public void ShowFirst() => _show.Set();

    /// <summary>Gives the session free again.</summary>
    public void Dispose()
    {
        _wait?.Unregister(null);
        if (IsFirst) _mutex.ReleaseMutex();
        _mutex.Dispose();
        _show.Dispose();
    }
}
