using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Actions;

namespace ScanTalon.App.ViewModels;

// The log of documents handed on (see SaveActionLog): what was sent where, what the receiver said, and
// "Run again" for one that went wrong.
public sealed partial class MainViewModel
{
    /// <summary>Shows the log.</summary>
    [RelayCommand]
    private Task ShowSaveActionLogAsync() => _dialogs.ShowSaveActionLogAsync(_saveActionLog, RunLoggedActionAgainAsync);

    /// <summary>
    /// "Run again" in the log: runs the entry's action, as it is set up now, for the entry's document. If
    /// its receiver still cannot be reached, it goes in the queue like after a save.
    /// </summary>
    /// <returns>What happened, for the log view.</returns>
    private async Task<string> RunLoggedActionAgainAsync(SaveActionLogEntry entry)
    {
        var action = ReadableActions().FirstOrDefault(a => a.Name == entry.ActionName && !a.BeforeSave);
        if (action is null) return Strings.Queue_GaveUp_ActionGone;
        var outcome = (await _mediator.Send(new RunSaveActionsCommand([action], entry.Document, IgnoreConditions: true, LogAs: SaveActionLogKind.Retry))).Single();
        if (outcome.Queued) await RefreshWaitingActionsAsync();
        return Text.Format(outcome.Succeeded ? Strings.Actions_TestOk : Strings.Actions_TestFailed, outcome.Detail,
            System.IO.Path.GetFileName(entry.Document.Files.FirstOrDefault() ?? ""));
    }
}
