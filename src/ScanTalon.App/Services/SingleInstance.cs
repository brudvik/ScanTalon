using System.IO;
using System.IO.Pipes;
using System.Threading;

namespace ScanTalon.App.Services;

/// <summary>
/// Keeps one ScanTalon per Windows user session. A second start hands its command line to the first one
/// and ends: with no arguments the first one shows its window; with <c>--scan</c> it scans (see <see cref="CommandLine"/>).
/// </summary>
/// <remarks>
/// <para>
/// Two copies would fight over Ctrl+Alt+S and put the computer on the scanner's panel twice. The mutex is
/// "Local\", so each signed-in user has their own ScanTalon on a shared computer.
/// </para>
/// <para>
/// The arguments go through a named pipe that only the same Windows user can open
/// (<see cref="PipeOptions.CurrentUserOnly"/>); its name holds the user and the session.
/// </para>
/// </remarks>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\ScanTalon.Instance";

    private static readonly string PipeName = $"ScanTalon.{Environment.UserDomainName}.{Environment.UserName}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Claims the session; <see cref="IsFirst"/> says whether another ScanTalon had it.</summary>
    /// <param name="received">Called (on a pool thread) with the arguments of a later start.</param>
    public SingleInstance(Action<string[]> received)
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var created);
        IsFirst = created;
        if (created) _ = ListenAsync(received);
    }

    /// <summary>True when this is the only ScanTalon in the session.</summary>
    public bool IsFirst { get; }

    /// <summary>Hands <paramref name="args"/> to the ScanTalon that runs already; false when it could not be reached.</summary>
    public static bool SendToFirst(IReadOnlyList<string> args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(3000);
            using var writer = new StreamWriter(client);
            writer.Write(string.Join('\n', args));
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Gives the session free again.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        if (IsFirst) _mutex.ReleaseMutex();
        _mutex.Dispose();
    }

    private async Task ListenAsync(Action<string[]> received)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_stop.Token);
                using var reader = new StreamReader(server);
                var text = await reader.ReadToEndAsync(_stop.Token);
                received(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (UnauthorizedAccessException)
            {
                // Another Windows user made a pipe of this name first. Later starts cannot reach this one, and
                // as their client only connects to a pipe of the same user, nothing reaches the other user.
                return;
            }
            catch (IOException)
            {
                // A start that gave up halfway, or the pipe is busy: wait a moment, so a repeated failure does not spin.
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(250), _stop.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}

/// <summary>
/// What ScanTalon was started with: <c>--scan</c> scans into the save folder (with <c>--profile "Name"</c>,
/// with that scan profile), <c>--background</c> starts it hidden; anything else shows the window.
/// </summary>
/// <param name="Scan">Scan into the save folder.</param>
/// <param name="Profile">The scan profile's name for the scan, or null for the settings chosen in the app.</param>
/// <param name="Background">Start hidden in the notification area (with Windows).</param>
internal sealed record CommandLine(bool Scan, string? Profile, bool Background)
{
    /// <summary>Reads the arguments; unknown ones are ignored.</summary>
    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        string? profile = null;
        for (var i = 0; i < args.Count - 1; i++)
            if (args[i].Equals("--profile", StringComparison.OrdinalIgnoreCase)) profile = args[i + 1].Trim();
        return new CommandLine(args.Any(a => a.Equals("--scan", StringComparison.OrdinalIgnoreCase)), profile,
            args.Any(a => a.Equals(StartWithWindows.BackgroundArgument, StringComparison.OrdinalIgnoreCase)));
    }
}
