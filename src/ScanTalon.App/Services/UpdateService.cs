using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace ScanTalon.App.Services;

/// <summary>What a look for a new version found.</summary>
public enum UpdateState
{
    /// <summary>This ScanTalon was not installed with Setup (run from a build folder), so it cannot update itself.</summary>
    NotInstalled,

    /// <summary>The newest version is the one running.</summary>
    UpToDate,

    /// <summary>A newer version is downloaded and is used from the next start.</summary>
    Ready,

    /// <summary>GitHub could not be reached, or the download failed; the reason is in the log.</summary>
    Failed
}

/// <summary>The outcome of looking for a new version.</summary>
/// <param name="State">What was found.</param>
/// <param name="Version">The new version when <see cref="UpdateState.Ready"/>, e.g. "0.5.0".</param>
public sealed record UpdateCheck(UpdateState State, string? Version = null);

/// <summary>
/// Looks for new versions in the GitHub releases and downloads them, with Velopack. A downloaded version
/// is put in place when ScanTalon restarts: at once when the user chooses "Restart now", otherwise at the
/// next start (Velopack applies a waiting update before the app runs).
/// </summary>
/// <remarks>
/// Only the releases of the repository in <see cref="AppInfo.Repository"/> are read, and only their
/// <c>releases.win.json</c> and packages are downloaded; each package is checked against the SHA-256 in
/// that list. Nothing about the user or the computer is sent. Pre-releases are not offered.
/// </remarks>
public sealed class UpdateService
{
    /// <summary>
    /// An environment variable naming a folder (or web address) to read updates from instead of GitHub, for
    /// trying a release on this computer before it is published: <c>tools/publish.ps1</c> without
    /// <c>-Release</c> writes such a folder to <c>releases\&lt;version&gt;</c>.
    /// </summary>
    public const string SourceVariable = "SCANTALON_UPDATE_SOURCE";

    private readonly ILogger<UpdateService> _logger;

    /// <summary>Velopack's manager, or null when ScanTalon was not installed with Setup.</summary>
    private readonly UpdateManager? _manager;

    /// <summary>Only one look at a time: the daily check and the menu command may meet.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Prepares the manager; a build run from its folder (development) gets none.</summary>
    /// <param name="logger">Where failures to reach GitHub are written.</param>
    public UpdateService(ILogger<UpdateService> logger)
    {
        _logger = logger;
        try
        {
            var local = Environment.GetEnvironmentVariable(SourceVariable);
            var manager = string.IsNullOrWhiteSpace(local)
                ? new UpdateManager(new GithubSource(AppInfo.Repository, accessToken: null, prerelease: false))
                : new UpdateManager(local);
            if (manager.IsInstalled) _manager = manager;
        }
        catch (Exception ex)
        {
            // Velopack could not read its own files next to the exe: run on without updates.
            _logger.LogWarning(ex, "Updates are not available");
        }
    }

    /// <summary>True when this ScanTalon was installed with Setup and can update itself.</summary>
    public bool CanUpdate => _manager is not null;

    /// <summary>The version waiting to be put in place at the next start, or null.</summary>
    public string? ReadyVersion => _manager?.UpdatePendingRestart?.Version.ToString();

    /// <summary>Looks for a newer version and downloads it; quiet about failures except in the result.</summary>
    /// <param name="cancellationToken">Stops the download, for instance when the app closes.</param>
    public async Task<UpdateCheck> CheckAndDownloadAsync(CancellationToken cancellationToken = default)
    {
        if (_manager is null) return new UpdateCheck(UpdateState.NotInstalled);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (ReadyVersion is { } waiting) return new UpdateCheck(UpdateState.Ready, waiting);
            if (await _manager.CheckForUpdatesAsync() is not { } update) return new UpdateCheck(UpdateState.UpToDate);
            await _manager.DownloadUpdatesAsync(update, progress: null, cancellationToken);
            var version = update.TargetFullRelease.Version.ToString();
            _logger.LogInformation("Version {Version} is downloaded and is used from the next start", version);
            return new UpdateCheck(UpdateState.Ready, version);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Offline, GitHub busy, a broken download: the next look tries again.
            _logger.LogWarning(ex, "Could not look for a new version");
            return new UpdateCheck(UpdateState.Failed);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Asks Velopack to put the downloaded version in place as soon as this process has ended, and to start
    /// ScanTalon again. The caller then closes the app the normal way, so the settings are saved.
    /// </summary>
    public void ApplyAfterExit()
    {
        if (_manager?.UpdatePendingRestart is not { } pending) return;
        _manager.WaitExitThenApplyUpdates(pending, silent: false, restart: true);
    }
}
