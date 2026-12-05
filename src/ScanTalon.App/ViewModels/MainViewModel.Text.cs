using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Application.Documents.Text;

namespace ScanTalon.App.ViewModels;

// The recognised text of the document: copied to the clipboard, or saved as a Word document or a .txt file.
public sealed partial class MainViewModel
{
    /// <summary>Reads the text of the pages (the selected ones when several are selected) and copies it.</summary>
    [RelayCommand(CanExecute = nameof(CanReadText))]
    private Task CopyTextAsync() => RunAsync(() => Strings.Busy_ReadingText, async ct =>
    {
        var text = await ReadTextAsync(ct);
        if (text is null) return;
        Clipboard.SetText(text);
        ShowSuccess(() => Strings.Msg_TextCopied_Title, () => Strings.Msg_TextCopied);
    });

    /// <summary>
    /// Reads the text of the pages and saves it as an editable Word document, in paragraphs and headings with
    /// a new page per scanned page, or as a plain text file (UTF-8): the save dialog's file type decides.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanReadText))]
    private async Task SaveTextAsync()
    {
        var path = _dialogs.AskSaveFile(Strings.Dialog_SaveText_Title, Strings.Dialog_Filter_Text, ".docx",
            _settings.SaveFolder, Strings.Save_FallbackTitle + ".docx");
        if (path is null) return;

        await RunAsync(() => Strings.Busy_ReadingText, async ct =>
        {
            if (Path.GetExtension(path).Equals(".docx", StringComparison.OrdinalIgnoreCase))
            {
                var pages = HasSeveralSelected ? SelectedPageIds : null;
                var title = string.IsNullOrWhiteSpace(PdfTitle) ? null : PdfTitle;
                if (await _mediator.Send(new ExportWordCommand(path, SelectedOcrLanguage!.Tag, pages, title), ct) == 0)
                {
                    ShowInfo(() => Strings.Msg_NoText_Title, () => Strings.Msg_NoText);
                    return;
                }
            }
            else
            {
                var text = await ReadTextAsync(ct);
                if (text is null) return;
                await File.WriteAllTextAsync(path, text, ct);
            }
            ShowSuccess(() => Strings.Msg_TextSaved_Title, () => Path.GetFileName(path));
        });
    }

    private bool CanReadText() => HasPages && HasOcr && SelectedOcrLanguage is not null && !IsBusy;

    /// <summary>The text of the selected pages (or all of them); null, after telling the user, when there was none.</summary>
    private async Task<string?> ReadTextAsync(CancellationToken ct)
    {
        var pages = HasSeveralSelected ? SelectedPageIds : null;
        var text = await _mediator.Send(new GetDocumentTextQuery(SelectedOcrLanguage!.Tag, pages), ct);
        if (text.Length > 0) return text;
        ShowInfo(() => Strings.Msg_NoText_Title, () => Strings.Msg_NoText);
        return null;
    }
}
