using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;

namespace ScanTalon.App.ViewModels;

// New versions: a quiet look shortly after start and then once a day (ScanTalon may stay by the clock for
// weeks), a download in the background, and a message with "Restart now" when the new version is ready.
// The message never interrupts work: it waits until no scan or save is running and no other message is open.
public sealed partial class MainViewModel
{
    /// <summary>How long after start the first look waits, so it does not compete with finding the scanner.</summary>
    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromMinutes(1);

    /// <summary>How often ScanTalon looks again while it runs.</summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);

    /// <summary>How often a ready message waiting for a free moment tries again.</summary>
    private static readonly TimeSpan MessageRetry = TimeSpan.FromSeconds(30);

    /// <summary>Look for new versions by itself; the user can turn it off in the Help menu.</summary>
    [ObservableProperty]
    public partial bool CheckForUpdates { get; set; }

    /// <summary>True when this ScanTalon was installed with Setup, so the update commands are offered.</summary>
    public bool CanUpdate => _updates.CanUpdate;

    /// <summary>Raised when the user chose to restart into a new version; the window closes the app.</summary>
    public event EventHandler? RestartForUpdateRequested;

    partial void OnCheckForUpdatesChanged(bool value) => _settings.CheckForUpdates = value;

    /// <summary>Starts the quiet looks; called once at start-up.</summary>
    private void StartUpdateChecks()
    {
        CheckForUpdates = _settings.CheckForUpdates;
        // Not awaited, and nothing to stop at exit: a waiting delay does not keep the process alive.
        if (_updates.CanUpdate) _ = CheckForUpdatesLoopAsync(CancellationToken.None);
    }

    /// <summary>Looks after a minute and then every day, as long as looking is turned on.</summary>
    private async Task CheckForUpdatesLoopAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(FirstCheckDelay, ct);
            while (!ct.IsCancellationRequested)
            {
                if (CheckForUpdates && await _updates.CheckAndDownloadAsync(ct) is { State: UpdateState.Ready, Version: { } version })
                {
                    await ShowUpdateReadyWhenFreeAsync(version, ct);
                    return; // one ready version is enough; the next start looks again
                }
                await Task.Delay(CheckInterval, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Only a cancelled token ends the loop early; none is passed today.
        }
    }

    /// <summary>Waits until nothing is running and no other message is open, then tells that the new version is ready.</summary>
    private async Task ShowUpdateReadyWhenFreeAsync(string version, CancellationToken ct)
    {
        while (IsBusy || IsInfoOpen) await Task.Delay(MessageRetry, ct);
        ShowUpdateReady(version);
    }

    /// <summary>"Version 0.5.0 is ready", with "Restart now".</summary>
    private void ShowUpdateReady(string version) =>
        ShowMessage(() => Strings.Update_Ready_Title, () => Text.Format(Strings.Update_Ready, version),
            Wpf.Ui.Controls.InfoBarSeverity.Informational,
            new MessageAction(() => Strings.Update_RestartNow, () =>
            {
                RestartForUpdateRequested?.Invoke(this, EventArgs.Empty);
                return Task.CompletedTask;
            }));

    /// <summary>Help → Check for updates: looks at once and says what it found.</summary>
    [RelayCommand]
    private async Task CheckForUpdatesNowAsync()
    {
        var result = await _updates.CheckAndDownloadAsync();
        switch (result.State)
        {
            case UpdateState.Ready:
                ShowUpdateReady(result.Version!);
                break;
            case UpdateState.UpToDate:
                ShowSuccess(() => Strings.Update_UpToDate_Title, () => Text.Format(Strings.Update_UpToDate, AppInfo.Version));
                break;
            case UpdateState.NotInstalled:
                ShowInfo(() => Strings.Update_NotInstalled_Title, () => Strings.Update_NotInstalled);
                break;
            default:
                ShowWarning(() => Strings.Update_Failed_Title, () => Strings.Update_Failed);
                break;
        }
    }

    /// <summary>Puts the downloaded version in place once the app has closed; the window closes it right after.</summary>
    public void ApplyUpdateAfterExit() => _updates.ApplyAfterExit();
}
