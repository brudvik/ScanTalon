using System.IO;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Application.Scanning.Commands;

namespace ScanTalon.App.ViewModels;

// "Scan to folder": scan, name and save in one go, without any question, for stacks of mail and
// receipts that all go to the same folder.
public sealed partial class MainViewModel
{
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
