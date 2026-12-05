using System.Net.NetworkInformation;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Actions;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// The queue of actions after saving that could not reach their receiver (see SaveActionQueue): tried
// again every minute while ScanTalon runs, at once when the network comes back, and given up after a day.
public sealed partial class MainViewModel
{
    private DispatcherTimer? _queueTimer;
    private int _waitingActions;

    /// <summary>Raised when waiting actions were given up, so the window can say it with a Windows notification when it is out of sight.</summary>
    public event EventHandler? SaveActionsGivenUp;

    /// <summary>How many actions wait to be tried again.</summary>
    public int WaitingActions
    {
        get => _waitingActions;
        private set
        {
            if (!SetProperty(ref _waitingActions, value)) return;
            OnPropertyChanged(nameof(HasWaitingActions));
            OnPropertyChanged(nameof(WaitingActionsText));
        }
    }

    /// <summary>True when something waits, which shows the line with "Try now" and "Discard" in the Save card.</summary>
    public bool HasWaitingActions => WaitingActions > 0;

    /// <summary>"2 wait to be handed on; tried again by itself".</summary>
    public string WaitingActionsText => Text.Format(Strings.Queue_Waiting, WaitingActions);

    /// <summary>
    /// Starts trying the waiting actions: all that were left from the last run at once (their wait was
    /// meant for a ScanTalon that kept running), then every minute and when the network comes back.
    /// </summary>
    private async Task StartActionQueueAsync()
    {
        _queueTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _queueTimer.Tick += async (_, _) => await RetryWaitingActionsAsync(allNow: false);
        _queueTimer.Start();
        // Raised on a thread-pool thread; the retry runs on the UI thread like everything else here.
        NetworkChange.NetworkAvailabilityChanged += (_, e) =>
        {
            if (e.IsAvailable) System.Windows.Application.Current?.Dispatcher.BeginInvoke(async () => await RetryWaitingActionsAsync(allNow: true));
        };
        await RetryWaitingActionsAsync(allNow: true);
    }

    /// <summary>"Try now": tries every waiting action at once.</summary>
    [RelayCommand]
    private Task RetryWaitingActionsNowAsync() => RetryWaitingActionsAsync(allNow: true, report: true);

    /// <summary>"Discard": stops trying the waiting actions; the saved files stay where they are.</summary>
    [RelayCommand]
    private async Task DiscardWaitingActionsAsync()
    {
        if (await _dialogs.ChooseAsync(Strings.Queue_Discard_Title, Text.Format(Strings.Queue_Discard_Message, WaitingActions),
                Strings.Queue_Discard, Strings.Common_Cancel) != Choice.Primary) return;
        await _saveActionQueue.RemoveAsync(null);
        WaitingActions = 0;
    }

    /// <summary>Tries the waiting actions that are due (or all), and tells the user about those given up.</summary>
    /// <param name="allNow">Try all, not only those whose wait is over.</param>
    /// <param name="report">Say how it went also when nothing was given up (after "Try now").</param>
    private async Task RetryWaitingActionsAsync(bool allNow, bool report = false)
    {
        try
        {
            var actions = _settings.SaveActions.Select(a => a with { Headers = Secrets.Unprotect(a.Headers) }).ToList();
            var round = await _mediator.Send(new RetrySaveActionsCommand(actions, allNow));
            WaitingActions = round.Waiting;
            if (round.GivenUp.Count > 0) ReportGivenUp(round.GivenUp, actions);
            else if (report && round.Waiting > 0) ShowWarning(() => Strings.Queue_StillWaiting_Title, () => Text.Format(Strings.Queue_StillWaiting, round.Waiting));
            else if (report || round.Sent > 0 && !IsBusy) ShowSuccess(() => Strings.Actions_Retried_Title, () => Text.Format(Strings.Queue_Sent, round.Sent));
        }
        catch (Exception ex)
        {
            // A round that goes wrong must not take the timer with it; the next round tries again.
            _logger.LogWarning(ex, "Trying the waiting actions failed");
        }
    }

    /// <summary>Puts a queued action in the count right away, so the Save card shows it without waiting for the timer.</summary>
    private async Task RefreshWaitingActionsAsync() => WaitingActions = (await _saveActionQueue.ItemsAsync()).Count;

    /// <summary>
    /// "Gave up": names the first action, the file and the last error; "Try again" runs them once more
    /// (and queues them again if the receiver still cannot be reached).
    /// </summary>
    private void ReportGivenUp(IReadOnlyList<GivenUpSaveAction> givenUp, IReadOnlyList<Domain.Documents.SaveAction> actions)
    {
        var first = givenUp[0];
        var why = first.Reason switch
        {
            GiveUpReason.TooOld => Text.Format(Strings.Queue_GaveUp_TooOld, first.Item.LastError),
            GiveUpReason.Refused => first.Item.LastError,
            GiveUpReason.ActionGone => Strings.Queue_GaveUp_ActionGone,
            _ => Strings.Queue_GaveUp_FileGone
        };
        var retry = givenUp.Where(g => g.Reason is GiveUpReason.TooOld or GiveUpReason.Refused).ToList();
        ShowMessage(() => Strings.Queue_GaveUp_Title,
            () => Text.Format(Strings.Queue_GaveUp, first.Item.ActionName, System.IO.Path.GetFileName(first.Item.Document.Files.FirstOrDefault() ?? ""), why)
                  + (givenUp.Count > 1 ? " " + Text.Format(Strings.Actions_MoreFailed, givenUp.Count - 1) : ""),
            Wpf.Ui.Controls.InfoBarSeverity.Warning,
            retry.Count == 0 ? null : new MessageAction(() => Strings.Action_TryAgain, () => RunAsync(() => Strings.Busy_SaveActions, async ct =>
            {
                var still = 0;
                foreach (var item in retry.Select(g => g.Item))
                {
                    var action = actions.FirstOrDefault(a => a.Name == item.ActionName);
                    if (action is null || !(await _mediator.Send(new RunSaveActionsCommand([action], item.Document, IgnoreConditions: true), ct)).All(o => o.Succeeded))
                        still++;
                }
                await RefreshWaitingActionsAsync();
                if (still == 0) ShowSuccess(() => Strings.Actions_Retried_Title, () => Strings.Actions_Retried);
                else ShowWarning(() => Strings.Actions_Failed_Title, () => Text.Format(Strings.Actions_StillFailing, still));
            })));
        SaveActionsGivenUp?.Invoke(this, EventArgs.Empty);
    }
}
