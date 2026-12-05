using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using Wpf.Ui.Controls;

namespace ScanTalon.App.ViewModels;

/// <summary>A button in the message bar: its text (kept as a function, so it follows a language change) and what it does.</summary>
/// <param name="Text">The button text, e.g. "Undo".</param>
/// <param name="Run">What pressing it does; the message closes first.</param>
public sealed record MessageAction(Func<string> Text, Func<Task> Run);

// Buttons in the message bar that act on the message: "Undo" after a change that is easy to regret, and
// the step that usually solves a problem ("Try again", "Scan from the glass") after a failure.
public sealed partial class MainViewModel
{
    /// <summary>The message's button, or null when it has none.</summary>
    private MessageAction? _infoAction;

    /// <summary>The text of the message's button.</summary>
    public string InfoActionText => _infoAction?.Text() ?? "";

    /// <summary>True when the open message has a button.</summary>
    public bool HasInfoAction => _infoAction is not null && IsInfoOpen;

    /// <summary>Does what the message's button offers, closing the message first.</summary>
    [RelayCommand]
    private async Task RunInfoActionAsync()
    {
        if (_infoAction is not { } action) return;
        CloseInfo();
        await action.Run();
    }

    /// <summary>A success message with an "Undo" button, after a change that is easy to regret (deleting, "New").</summary>
    private void ShowUndoable(Func<string> title, Func<string> message) =>
        ShowMessage(title, message, InfoBarSeverity.Success, UndoAction());

    /// <summary>"Undo", for adding to a message about a change.</summary>
    private MessageAction UndoAction() => new(() => Strings.Info_Undo, async () =>
    {
        if (UndoCommand.CanExecute(null)) await UndoCommand.ExecuteAsync(null);
    });

    /// <summary>The step that usually solves <paramref name="code"/>, or null when there is none worth a button.</summary>
    /// <param name="code">What went wrong.</param>
    /// <param name="retry">Runs the failed operation again.</param>
    private MessageAction? ActionFor(ErrorCode code, Func<Task> retry) => code switch
    {
        // The feeder was empty, but there may be a sheet on the glass.
        ErrorCode.FeederEmpty or ErrorCode.NoPagesFromFeeder when Sources.FirstOrDefault(s => s.Value == ScanSource.Platen) is { } platen =>
            new(() => Strings.Action_ScanFromGlass, async () =>
            {
                SelectedSource = platen;
                await retry();
            }),
        ErrorCode.ScannerBusy or ErrorCode.ScannerNotReady or ErrorCode.ScannerTimedOut or ErrorCode.ScannerNoAnswer
            or ErrorCode.ScannerStopped or ErrorCode.NoImageReceived =>
            new(() => Strings.Action_TryAgain, retry),
        ErrorCode.ScannerUnreachable or ErrorCode.ScannerDisconnected =>
            new(() => Strings.Action_FindScanners, () => RefreshScannersCommand.ExecuteAsync(null)),
        ErrorCode.OcrLanguageMissing =>
            new(() => Strings.Action_InstallLanguage, () =>
            {
                _dialogs.Open("ms-settings:regionlanguage");
                return Task.CompletedTask;
            }),
        ErrorCode.SaveLocationMissing =>
            new(() => Strings.Action_ChooseFolder, () =>
            {
                ChooseSaveFolder();
                return Task.CompletedTask;
            }),
        _ => null
    };
}
