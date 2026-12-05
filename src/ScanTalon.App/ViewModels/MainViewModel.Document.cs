using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Commands;

namespace ScanTalon.App.ViewModels;

// The document as a whole: starting a new one and saving it as a PDF.
public sealed partial class MainViewModel
{
    /// <summary>The PDF saved last in this session, for "Open PDF" and "Show in folder"; null before the first save.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenLastPdfCommand), nameof(ShowLastPdfInFolderCommand))]
    public partial string? LastSavedPdf { get; set; }

    /// <summary>True while the message bar shows "PDF saved" (and not some later message).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastSavedPdf))]
    public partial bool IsPdfSavedMessage { get; set; }

    /// <summary>Shows the PDF buttons in the message bar while the "PDF saved" message is open.</summary>
    public bool HasLastSavedPdf => IsPdfSavedMessage && IsInfoOpen;

    private bool HasSavedPdf() => LastSavedPdf is not null;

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

    /// <summary>Asks where to save, then writes the PDF; with "Searchable PDF" the text is recognised first.</summary>
    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private async Task SavePdfAsync()
    {
        var suggestedName = Text.Format(Strings.Save_SuggestedName, DateTime.Now);
        var path = _dialogs.AskSavePdfPath(_settings.SaveFolder, suggestedName);
        if (path is null) return;

        var language = SearchablePdf ? SelectedOcrLanguage?.Tag : null;
        Func<string> busy = language is null ? () => Strings.Busy_SavePdf : () => Strings.Busy_ReadingText;
        await RunAsync(busy, async ct =>
        {
            // Changes that arrive while the PDF is written are not in it, so remember where it started.
            var snapshot = _changes;
            var result = await _mediator.Send(new ExportPdfCommand(path, language), ct);
            _settings.SaveFolder = Path.GetDirectoryName(path);
            _savedChanges = snapshot;
            ShowSuccess(() => Strings.Msg_PdfSaved_Title, () => SavedText(result, language is not null));
            LastSavedPdf = result.Path;
            IsPdfSavedMessage = true;
        });
    }

    /// <summary>"Letter.pdf (3 pages, searchable)".</summary>
    private static string SavedText(ExportPdfResult result, bool searchable)
    {
        var details = Text.Pages(result.PageCount);
        if (searchable)
            details = Text.Format(result.WordsRecognized > 0 ? Strings.Pdf_Searchable : Strings.Pdf_NoTextFound, details);
        return Text.Format(Strings.Msg_PdfSaved, Path.GetFileName(result.Path), details);
    }

    /// <summary>Opens the saved PDF in the default PDF viewer.</summary>
    [RelayCommand(CanExecute = nameof(HasSavedPdf))]
    private void OpenLastPdf()
    {
        if (LastSavedPdf is not null && File.Exists(LastSavedPdf)) _dialogs.Open(LastSavedPdf);
    }

    /// <summary>Opens Explorer with the saved PDF selected.</summary>
    [RelayCommand(CanExecute = nameof(HasSavedPdf))]
    private void ShowLastPdfInFolder()
    {
        if (LastSavedPdf is not null && File.Exists(LastSavedPdf)) _dialogs.ShowInFolder(LastSavedPdf);
    }

    /// <summary>Shows "Reading the text – page 2 of 5 …" while the PDF is being made searchable.</summary>
    public void Receive(ExportProgressMessage message)
    {
        if (!IsBusy || _cts?.IsCancellationRequested == true) return;
        SetBusyText(() => Text.Format(Strings.Busy_ReadingTextPage, message.Page, message.PageCount));
    }
}
