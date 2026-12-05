using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

// The document as a whole: starting a new one and saving it.
public sealed partial class MainViewModel
{
    /// <summary>The file saved last in this session, for "Open" and "Show in folder"; null before the first save.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenLastFileCommand), nameof(ShowLastFileInFolderCommand))]
    public partial string? LastSavedFile { get; set; }

    /// <summary>True while the message bar shows "Saved" (and not some later message).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastSavedFile))]
    public partial bool IsSavedMessage { get; set; }

    /// <summary>Shows the file buttons in the message bar while the "Saved" message is open.</summary>
    public bool HasLastSavedFile => IsSavedMessage && IsInfoOpen;

    private bool HasSavedFile() => LastSavedFile is not null;

    private bool CanUseDocument() => !IsBusy && Pages.Count > 0;

    /// <summary>Starts a new document, asking first when there are unsaved pages.</summary>
    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private async Task ClearAsync()
    {
        if (HasUnsavedPages &&
            !await _dialogs.ConfirmAsync(Strings.Confirm_NewDocument_Title, Text.Format(Strings.Confirm_NewDocument, PagesHeader), Strings.Confirm_Discard))
            return;

        var count = Pages.Count;
        await _mediator.Send(new ClearDocumentCommand());
        ShowPreview = true;
        if (count > 0) ShowUndoable(() => Strings.Msg_Cleared_Title, () => Text.Format(Strings.Msg_Cleared, Text.Pages(count)));
        else CloseInfo();
    }

    /// <summary>
    /// Saves the document in the chosen format: straight into the save folder when "save without asking"
    /// is on, otherwise through the save dialog. With "Searchable PDF" the text is recognised first.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private Task SaveAsync() => SaveDocumentAsync(alwaysAsk: false);

    /// <summary>Saves the document, always asking where.</summary>
    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private Task SaveAsAsync() => SaveDocumentAsync(alwaysAsk: true);

    /// <summary>
    /// Saves only the pages selected in the list, as one file and always asking where. The document
    /// still counts as unsaved: most of it is not in the file.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveSelected))]
    private Task SaveSelectedAsync() => SaveDocumentAsync(alwaysAsk: true, SelectedPageIds);

    private bool CanSaveSelected() => HasSeveralSelected && !IsBusy;

    /// <summary>Asks where to save unless saving without asking, and writes the file(s) as the busy operation.</summary>
    /// <param name="alwaysAsk">Show the save dialog even when saving without asking is on.</param>
    /// <param name="only">Save only these pages, unsplit; null saves the whole document.</param>
    private Task SaveDocumentAsync(bool alwaysAsk, IReadOnlyList<Guid>? only = null) =>
        RunAsync(SaveBusyText(), ct => WriteDocumentAsync(
            only, only is null ? Split : SplitMode.None, alwaysAsk ? null : AutoSaveFolder, marksSaved: only is null, ct));

    /// <summary>What saving starts with: suggesting a name, reading the text, or just saving.</summary>
    private Func<string> SaveBusyText() =>
        FileNameTemplate.NeedsText(FileNamePattern) && HasOcr ? () => Strings.Busy_SuggestingName
        : SearchableLanguage is not null ? () => Strings.Busy_ReadingText
        : () => Strings.Busy_SavePdf;

    /// <summary>
    /// Plans the file(s) and their names (reading the first page's text when the name pattern uses it),
    /// asks where to save unless a folder is given, and writes them. Runs inside a busy operation.
    /// </summary>
    /// <param name="only">The pages to save; null saves every page.</param>
    /// <param name="split">Whether and where to split the pages into several files.</param>
    /// <param name="folder">Save into this folder without asking; null asks.</param>
    /// <param name="marksSaved">The file(s) hold the whole document, so it no longer counts as unsaved.</param>
    /// <param name="ct">Cancels the save; files of a split stack written so far are removed again.</param>
    /// <returns>False when the user cancelled a dialog or there was nothing to save.</returns>
    private async Task<bool> WriteDocumentAsync(
        IReadOnlyList<Guid>? only, SplitMode split, string? folder, bool marksSaved, CancellationToken ct)
    {
        var format = Format;
        var quality = Quality;
        var searchable = SearchableLanguage;
        var details = CurrentPdfDetails();
        // The text is read for the name whenever the pattern needs it and Windows can read text,
        // also when the PDF is not to be searchable; it is cached, so a searchable PDF reuses it.
        // Filing by the archive rules needs the kind and sender too.
        // So do the facts written into a PDF's properties.
        // And the actions after saving, which pass the details on.
        var facts = WriteDocumentFacts && format is DocumentFormat.Pdf or DocumentFormat.PdfA || HasSaveActions;
        var naming = (FileNameTemplate.NeedsText(FileNamePattern) || ArchiveReadsText || facts) && HasOcr ? SelectedOcrLanguage?.Tag : null;

        // Changes that arrive while the file is written are not in it, so remember where it started. The
        // change messages of what came just before (the pages of "Scan to folder") are queued on the
        // dispatcher and may not have been counted yet: let them in first, or the saved pages would count
        // as unsaved.
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        var snapshot = _changes;
        var plan = await _mediator.Send(new PlanSaveQuery(FileNamePattern, Strings.Save_FallbackTitle, naming, SelectedProfileName, split, only,
            ReadInsights: ArchiveReadsText || facts, Hints: _settings.FieldHints.ToList()), ct);
        if (plan.Parts.Count == 0) return false;
        plan = await PrepareSaveAsync(plan, naming, ct);

        var targets = AskTargets(plan, format, folder);
        if (targets is null) return false; // the user cancelled the dialog

        SetBusyText(searchable is not null ? () => Strings.Busy_ReadingText : () => Strings.Busy_SavePdf);
        var results = new List<ExportResult>(targets.Count);
        try
        {
            foreach (var (part, path) in targets)
                results.Add(await _mediator.Send(new ExportDocumentCommand(path, format, quality, searchable, part.PageIds,
                    Details: DetailsFor(details, part, wholeDocument: only is null && targets.Count == 1)), ct));
        }
        catch when (results.Count > 0)
        {
            // Half a split stack is worse than none: remove the files of this save, then report.
            foreach (var file in results.SelectMany(r => r.Files)) TryDeleteFile(file);
            throw;
        }

        _settings.SaveFolder = Path.GetDirectoryName(targets[0].Path);
        if (folder is null && targets.Count == 1) LearnArchiveFolder(targets[0].Part, targets[0].Path);
        if (marksSaved) _savedChanges = snapshot;
        ShowSaved(results, searchable is not null);
        await RunSaveActionsAsync(await SavedDocumentsAsync(targets, results, wholeDocument: only is null && targets.Count == 1));
        return true;
    }

    /// <summary>
    /// Where each planned file goes: into <paramref name="folder"/> without asking, or else through the
    /// save dialog (one file) or the folder dialog (several files).
    /// </summary>
    /// <returns>The paths, or null when the user cancelled.</returns>
    private List<(SavePart Part, string Path)>? AskTargets(SavePlan plan, DocumentFormat format, string? folder)
    {
        var extension = format.Extension();
        if (folder is null && plan.Parts.Count == 1)
        {
            var path = _dialogs.AskSavePath(DialogFolder(plan.Parts[0]), plan.Parts[0].Name + extension, format);
            if (path is null) return null;
            // The dialog asks before replacing "Letter.jpg", but one file per page writes "Letter-1.jpg", … :
            // never replace such a set without asking; give the new one a free name instead.
            if (!format.IsSingleFile() && plan.Parts[0].PageIds.Count > 1 && HasNumberedSet(path))
                path = UniquePath(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path), extension, new HashSet<string>());
            return [(plan.Parts[0], path)];
        }

        // Saving without asking files each part by the archive rules; a folder the user picks is taken as it is.
        var chosen = folder is null ? _dialogs.AskFolder(_settings.SaveFolder) : null;
        if (folder is null && chosen is null) return null;
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return plan.Parts
            .Select(part => (part, UniquePath(chosen ?? ArchiveFolder(part, folder!), part.Name, extension, taken)))
            .ToList();
    }

    /// <summary>Deletes a file this save wrote; one that cannot be deleted is left (it is the user's folder).</summary>
    private void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not remove {File} after a cancelled save", path);
        }
    }

    /// <summary>Shows what was saved and offers to open it.</summary>
    /// <param name="results">One result per file set written (several when the stack was split).</param>
    /// <param name="searchable">Whether text recognition was asked for.</param>
    private void ShowSaved(IReadOnlyList<ExportResult> results, bool searchable)
    {
        var baseFolder = SaveFolder;
        ShowSuccess(() => Strings.Msg_PdfSaved_Title, () => SavedText(results, searchable, baseFolder));
        LastSavedFile = results[0].Path;
        IsSavedMessage = true;
        AddRecentFile(results[0].Path);
    }

    /// <summary>"Letter.pdf (3 pages, searchable)", or "4 files (9 pages) in Documents".</summary>
    /// <param name="results">The files written.</param>
    /// <param name="searchable">Whether text recognition was asked for.</param>
    /// <param name="baseFolder">The save folder: a file filed in a sub-folder of it says which ("in Accounts\2026").</param>
    private static string SavedText(IReadOnlyList<ExportResult> results, bool searchable, string baseFolder)
    {
        var files = results.SelectMany(r => r.Files).ToList();
        var pages = Text.Pages(results.Sum(r => r.PageCount));
        if (files.Count > 1)
            return Text.Format(Strings.Msg_FilesSaved, files.Count, pages, Path.GetFileName(Path.GetDirectoryName(files[0])));

        if (searchable)
            pages = Text.Format(results.Sum(r => r.WordsRecognized) > 0 ? Strings.Pdf_Searchable : Strings.Pdf_NoTextFound, pages);
        var text = Text.Format(Strings.Msg_PdfSaved, Path.GetFileName(files[0]), pages);
        var relative = Path.GetRelativePath(baseFolder, Path.GetDirectoryName(files[0]) ?? baseFolder);
        return relative is "." || relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? text
            : Text.Format(Strings.Msg_SavedIn, text, relative);
    }

    /// <summary>Opens the saved file in its default program.</summary>
    [RelayCommand(CanExecute = nameof(HasSavedFile))]
    private void OpenLastFile()
    {
        if (LastSavedFile is not null && File.Exists(LastSavedFile)) _dialogs.Open(LastSavedFile);
    }

    /// <summary>Opens Explorer with the saved file selected.</summary>
    [RelayCommand(CanExecute = nameof(HasSavedFile))]
    private void ShowLastFileInFolder()
    {
        if (LastSavedFile is not null && File.Exists(LastSavedFile)) _dialogs.ShowInFolder(LastSavedFile);
    }

    /// <summary>Shows "Reading the text – page 2 of 5 …" while the PDF is being made searchable.</summary>
    public void Receive(ExportProgressMessage message)
    {
        if (!IsBusy || _cts?.IsCancellationRequested == true) return;
        var text = message.Stage switch
        {
            ExportStage.FindingSeparators => Strings.Busy_FindingSeparators,
            ExportStage.TurningUpright => Strings.Busy_TurningUprightPage,
            ExportStage.Cleaning => Strings.Busy_CleaningPage,
            ExportStage.RemovingHoles => Strings.Busy_RemovingHolesPage,
            _ => Strings.Busy_ReadingTextPage
        };
        SetBusyText(() => Text.Format(text, message.Page, message.PageCount));
    }
}
