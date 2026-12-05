using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

// Bringing in pages from files (pictures and PDFs), and adding the document to the end of a PDF that
// already exists.
public sealed partial class MainViewModel
{
    /// <summary>Asks for pictures or PDFs and adds their pages to the end of the document.</summary>
    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task ImportAsync()
    {
        if (_dialogs.AskOpenFiles(Strings.Dialog_Import_Title, Strings.Dialog_Filter_Import, _settings.SaveFolder) is { Count: > 0 } paths)
            await ImportFilesAsync(paths);
    }

    /// <summary>Importing is possible whenever nothing else is running.</summary>
    private bool CanImport() => !IsBusy;

    /// <summary>Adds the pages of the files to the end of the document; also used for files dropped on the window.</summary>
    /// <param name="paths">Pictures and PDFs, in the order their pages are added.</param>
    public Task ImportFilesAsync(IReadOnlyList<string> paths) => RunAsync(() => Strings.Busy_Importing, async ct =>
    {
        var added = await _mediator.Send(new ImportFilesCommand(paths), ct);
        if (added > 0)
            ShowUndoable(() => Strings.Msg_Imported_Title,
                () => Text.Plural(added, null, Strings.Msg_Imported_One, Strings.Msg_Imported_Many));
    });

    /// <summary>
    /// Adds the document's pages to the end of a PDF the user picks, e.g. the second batch of a long
    /// contract. Searchable when "searchable PDF" is on.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUseDocument))]
    private async Task AppendToPdfAsync()
    {
        if (_dialogs.AskOpenFiles(Strings.Dialog_AppendPdf_Title, Strings.Dialog_Filter_Pdf, _settings.SaveFolder, multiple: false)
            is not [var path])
            return;

        var language = SearchablePdf && HasOcr ? SelectedOcrLanguage?.Tag : null;
        await RunAsync(language is not null ? () => Strings.Busy_ReadingText : () => Strings.Busy_SavePdf, async ct =>
        {
            var snapshot = _changes;
            var result = await _mediator.Send(
                new ExportDocumentCommand(path, DocumentFormat.Pdf, Quality, language, AppendToExisting: true), ct);
            _savedChanges = snapshot;
            ShowSaved([result], language is not null);
        });
    }
}
