using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain.Documents;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// Actions after saving: hand the saved document on to a program, a web address or a folder (see
// SaveAction). They run as part of the save, so a scan from the scanner's panel is handed on by itself.
public sealed partial class MainViewModel
{
    /// <summary>Where the save running now was started; set by the shortcut and the scanner's panel.</summary>
    private SaveSource _saveSource = SaveSource.App;

    /// <summary>The last document saved, for the test button in the actions dialog.</summary>
    private SavedDocument? _lastSaved;

    /// <summary>True when an action is on, so saving reads the document's text for its details.</summary>
    private bool HasSaveActions => _settings.SaveActions.Any(a => a.Enabled);

    /// <summary>"2 on: Paperless, Accounting", or "None", under the button in the Save card.</summary>
    public string SaveActionsSummary
    {
        get
        {
            var on = _settings.SaveActions.Where(a => a.Enabled).Select(a => a.Name).ToList();
            return on.Count == 0 ? Strings.Actions_None : Text.Format(Strings.Actions_Summary, on.Count, string.Join(", ", on));
        }
    }

    /// <summary>Opens the dialog for the actions after saving; saves them (headers encrypted) when the user confirms.</summary>
    [RelayCommand]
    private async Task EditSaveActionsAsync()
    {
        var readable = _settings.SaveActions.Select(a => a with { Headers = Secrets.Unprotect(a.Headers) }).ToList();
        var profiles = Profiles.Where(p => p.Value is not null).Select(p => p.Text).ToList();
        var edited = await _dialogs.EditSaveActionsAsync(readable, profiles, TestSaveActionAsync);
        if (edited is null) return;
        _settings.SaveActions = edited.Select(a => a with { Headers = Secrets.Protect(a.Headers.Trim()) }).ToList();
        // Now, so a new token is not lost if the app is ended abruptly.
        SaveSettings();
        OnPropertyChanged(nameof(SaveActionsSummary));
    }

    /// <summary>
    /// The test button: runs one action with the last saved document, whatever its conditions, and returns
    /// what happened, to show in the dialog.
    /// </summary>
    private async Task<string> TestSaveActionAsync(SaveAction action)
    {
        if (_lastSaved is null) return Strings.Actions_TestNoFile;
        try
        {
            var outcome = (await _mediator.Send(new RunSaveActionsCommand([action], _lastSaved, IgnoreConditions: true))).Single();
            return Text.Format(outcome.Succeeded ? Strings.Actions_TestOk : Strings.Actions_TestFailed, outcome.Detail, System.IO.Path.GetFileName(_lastSaved.Files[0]));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Testing {Action} failed", action.Name);
            return Text.Format(Strings.Actions_TestFailed, ex.Message, System.IO.Path.GetFileName(_lastSaved.Files[0]));
        }
    }

    /// <summary>
    /// After a save: runs the actions that apply to each file written, and reports those that failed with
    /// "Try again". The save itself stands either way.
    /// </summary>
    /// <param name="saved">Each part of the save with its files, the details read from it (with the user's corrections when it is the whole document).</param>
    private async Task RunSaveActionsAsync(IReadOnlyList<SavedDocument> saved)
    {
        if (saved.Count > 0) _lastSaved = saved[^1];
        if (!HasSaveActions) return;
        var actions = _settings.SaveActions.Select(a => a with { Headers = Secrets.Unprotect(a.Headers) }).ToList();
        var failed = new List<(SavedDocument Saved, SaveActionOutcome Outcome)>();
        foreach (var document in saved)
        {
            SetBusyText(() => Strings.Busy_SaveActions);
            foreach (var outcome in await _mediator.Send(new RunSaveActionsCommand(actions, document)))
                if (!outcome.Succeeded) failed.Add((document, outcome));
        }
        if (failed.Count == 0) return;

        var (_, first) = failed[0];
        ShowMessage(() => Strings.Actions_Failed_Title,
            () => Text.Format(Strings.Error_SaveActionFailed, first.Action.Name, first.Detail) + (failed.Count > 1 ? " " + Text.Format(Strings.Actions_MoreFailed, failed.Count - 1) : ""),
            Wpf.Ui.Controls.InfoBarSeverity.Warning,
            new MessageAction(() => Strings.Action_TryAgain, () => RunAsync(() => Strings.Busy_SaveActions, async ct =>
            {
                var still = 0;
                foreach (var (document, outcome) in failed)
                    if (!(await _mediator.Send(new RunSaveActionsCommand([outcome.Action], document, IgnoreConditions: true), ct)).All(o => o.Succeeded))
                        still++;
                if (still == 0) ShowSuccess(() => Strings.Actions_Retried_Title, () => Strings.Actions_Retried);
                else ShowWarning(() => Strings.Actions_Failed_Title, () => Text.Format(Strings.Actions_StillFailing, still));
            })));
    }

    /// <summary>The document as the actions get it, for one part of a save.</summary>
    private SavedDocument SavedDocumentFor(SavePart part, IReadOnlyList<string> files, bool wholeDocument)
    {
        var insights = part.Insights ?? DocumentInsights.None;
        if (wholeDocument) insights = _corrections.Aggregate(insights, (i, c) => InsightValues.With(i, c.Key, c.Value));
        return new SavedDocument(files, insights, SelectedProfileName, part.PageIds.Count, _saveSource);
    }
}
