using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Application.Scanning.Commands;

namespace ScanTalon.App.ViewModels;

// "Scan to folder": scan, name and save in one go, without any question, for stacks of mail and
// receipts that all go to the same folder; also from any program with Ctrl+Alt+S.
public sealed partial class MainViewModel
{
    /// <summary>
    /// Ctrl+Alt+S starts "Scan to folder" from any program, also with the window minimized. The window
    /// takes and gives back the combination when this changes (see <see cref="GlobalShortcutChanged"/>).
    /// </summary>
    [ObservableProperty]
    public partial bool UseGlobalShortcut { get; set; }

    /// <summary>Raised when <see cref="UseGlobalShortcut"/> changes, so the window can register or release the combination.</summary>
    public event EventHandler? GlobalShortcutChanged;

    partial void OnUseGlobalShortcutChanged(bool value)
    {
        _settings.GlobalShortcut = value;
        GlobalShortcutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Another program owns the combination: turn the option off again and say so.</summary>
    public void OnGlobalShortcutTaken()
    {
        UseGlobalShortcut = false;
        ShowWarning(() => Strings.Msg_ShortcutTaken_Title, () => Strings.Msg_ShortcutTaken);
    }

    /// <summary>The global shortcut was pressed: scan to the folder if a scan can start now, otherwise say why not.</summary>
    /// <param name="source">Where it was started, passed on to the actions after saving.</param>
    /// <returns>A task that ends when the scan and save are done.</returns>
    public async Task ScanToFolderFromShortcutAsync(ScanTalon.Application.Documents.Actions.SaveSource source = ScanTalon.Application.Documents.Actions.SaveSource.Shortcut)
    {
        _saveSource = source;
        try
        {
            if (ScanToFolderCommand.CanExecute(null)) await ScanToFolderCommand.ExecuteAsync(null);
            else ShowWarning(() => Strings.Msg_ShortcutNotNow_Title, () => IsBusy ? Strings.Msg_ShortcutBusy : Strings.Msg_ShortcutNoScanner);
        }
        finally
        {
            _saveSource = ScanTalon.Application.Documents.Actions.SaveSource.App;
        }
        HandsFreeScanFinished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// A scan started away from the window (Ctrl+Alt+S, the scanner's panel) is done, well or not; the
    /// message bar says how. The window then tells a user who is working in another program.
    /// </summary>
    public event EventHandler? HandsFreeScanFinished;

    /// <summary>
    /// Scans with the settings on the left and saves the new pages straight into the save folder, named
    /// by the file name pattern, in the chosen format and split as chosen.
    /// </summary>
    /// <remarks>
    /// <para>
    /// When everything in the list is saved already, the list is cleared first (undoably), so it shows
    /// just this batch; pages that are not saved yet are kept and left out of the file, never lost.
    /// </para>
    /// <para>
    /// The folder is the one under "Save" (Save card); when it is missing, the user is asked once and
    /// the choice is kept. The scan itself runs like an ordinary scan, so pages appear as they arrive;
    /// the view is only covered while the file is written, as edits then would not be in it.
    /// </para>
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanScanSingle))]
    private async Task ScanToFolderAsync()
    {
        if (!Directory.Exists(SaveFolder))
        {
            if (_dialogs.AskFolder(_settings.SaveFolder) is not { } chosen) return;
            SaveFolder = chosen;
        }
        var folder = SaveFolder;

        await RunAsync(() => Strings.Busy_ScanToFolder, async ct =>
        {
            if (Pages.Count > 0 && !HasUnsavedPages) await _mediator.Send(new ClearDocumentCommand(), ct);
            var before = (await _mediator.Send(new GetDocumentQuery(), ct)).Pages.Select(p => p.Id).ToHashSet();

            var photos = await PagesBeforeGlassScanAsync(ct);
            await _mediator.Send(new ScanPagesCommand(SelectedScanner!.BaseUri, BuildSettings(), CurrentScanOptions(), RotateBacks180), ct);
            CloseInfo();
            await CutOutPhotosAfterScanAsync(photos, ct);

            var added = (await _mediator.Send(new GetDocumentQuery(), ct)).Pages.Select(p => p.Id).Where(id => !before.Contains(id)).ToList();
            if (added.Count == 0) return;

            // From here the file is written: cover the view, as an edit now would not be in it.
            IsBusyBlocking = true;
            SetBusyText(SaveBusyText());
            await WriteDocumentAsync(added, Split, folder, marksSaved: before.Count == 0, ct);
        }, blocking: false);
    }
}
