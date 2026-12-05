using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Commands;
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

        await _mediator.Send(new ClearDocumentCommand());
        ShowPreview = true;
        CloseInfo();
    }

    /// <summary>Saves the document in the chosen format; with "Searchable PDF" the text is recognised first.</summary>
    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private Task SaveAsync() => SaveDocumentAsync();

    /// <summary>Saves the document, always asking where.</summary>
    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private Task SaveAsAsync() => SaveDocumentAsync();

    /// <summary>Asks where to save, then writes the file(s).</summary>
    private async Task SaveDocumentAsync()
    {
        var format = Format;
        var suggestedName = Text.Format(Strings.Save_SuggestedName, DateTime.Now) + format.Extension();
        var path = _dialogs.AskSavePath(_settings.SaveFolder, suggestedName, format);
        if (path is null) return;

        var language = SearchableLanguage;
        Func<string> busy = language is null ? () => Strings.Busy_SavePdf : () => Strings.Busy_ReadingText;
        await RunAsync(busy, async ct =>
        {
            // Changes that arrive while the file is written are not in it, so remember where it started.
            var snapshot = _changes;
            var result = await _mediator.Send(new ExportDocumentCommand(path, format, Quality, language), ct);
            _settings.SaveFolder = Path.GetDirectoryName(path);
            _savedChanges = snapshot;
            ShowSaved([result], language is not null);
        });
    }

    /// <summary>Shows what was saved and offers to open it.</summary>
    /// <param name="results">One result per file set written (several when the stack was split).</param>
    /// <param name="searchable">Whether text recognition was asked for.</param>
    private void ShowSaved(IReadOnlyList<ExportResult> results, bool searchable)
    {
        ShowSuccess(() => Strings.Msg_PdfSaved_Title, () => SavedText(results, searchable));
        LastSavedFile = results[0].Path;
        IsSavedMessage = true;
    }

    /// <summary>"Letter.pdf (3 pages, searchable)", or "4 files (9 pages) in Documents".</summary>
    private static string SavedText(IReadOnlyList<ExportResult> results, bool searchable)
    {
        var files = results.SelectMany(r => r.Files).ToList();
        var pages = Text.Pages(results.Sum(r => r.PageCount));
        if (files.Count > 1)
            return Text.Format(Strings.Msg_FilesSaved, files.Count, pages, Path.GetFileName(Path.GetDirectoryName(files[0])));

        if (searchable)
            pages = Text.Format(results.Sum(r => r.WordsRecognized) > 0 ? Strings.Pdf_Searchable : Strings.Pdf_NoTextFound, pages);
        return Text.Format(Strings.Msg_PdfSaved, Path.GetFileName(files[0]), pages);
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
        SetBusyText(() => Text.Format(Strings.Busy_ReadingTextPage, message.Page, message.PageCount));
    }
}
