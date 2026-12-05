using System.IO;
using Microsoft.Extensions.Logging;
using ScanTalon.App.Localization;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

// Sending the document by e-mail, and printing it. Both use the selected pages when several are selected.
public sealed partial class MainViewModel
{
    /// <summary>Where the files for e-mails are written; the mail program reads them from here.</summary>
    private static string MailFolder => Path.Combine(Path.GetTempPath(), "ScanTalon", "Mail");

    /// <summary>
    /// Saves the document with the current format and settings into a temporary folder and opens a new
    /// e-mail with it attached in the user's mail program. Without a mail program that answers, the file
    /// is shown in Explorer instead, to attach by hand.
    /// </summary>
    /// <remarks>
    /// The mail program is opened after the busy overlay is gone: many keep the call waiting until the
    /// message is sent or closed, and ScanTalon must stay usable meanwhile.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanShare))]
    private async Task EmailAsync()
    {
        IReadOnlyList<string>? files = null;
        string subject = "";
        await RunAsync(() => Strings.Busy_PreparingMail, async ct =>
        {
            RemoveOldMailFiles();
            var only = HasSeveralSelected ? SelectedPageIds : null;
            var naming = FileNameTemplate.NeedsText(FileNamePattern) && HasOcr ? SelectedOcrLanguage?.Tag : null;
            var plan = await _mediator.Send(new PlanSaveQuery(
                FileNamePattern, Strings.Save_FallbackTitle, naming, SelectedProfileName, SplitMode.None, only), ct);
            if (plan.Parts is not [var part]) return;

            var folder = Path.Combine(MailFolder, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, part.Name + Format.Extension());
            var result = await _mediator.Send(
                new ExportDocumentCommand(path, Format, Quality, SearchableLanguage, part.PageIds, Details: CurrentPdfDetails()), ct);
            files = result.Files;
            subject = part.Name;
        });
        if (files is null) return; // cancelled, failed (already reported) or nothing to send

        if (await _mail.ComposeAsync(files, subject)) return;
        _dialogs.ShowInFolder(files[0]);
        ShowWarning(() => Strings.Msg_NoMailProgram_Title, () => Strings.Msg_NoMailProgram);
    }

    /// <summary>Prints the pages (the selected ones when several are selected), each fitted to the paper.</summary>
    [RelayCommand(CanExecute = nameof(CanShare))]
    private void Print()
    {
        var pages = Pages.Where(p => !HasSeveralSelected || p.IsSelected).Select(p => new PrintPage(p.ImagePath, p.Rotation)).ToList();
        try
        {
            if (_printer.Print(pages, Strings.Save_FallbackTitle))
                ShowSuccess(() => Strings.Msg_Printed_Title, () => Text.Pages(pages.Count));
        }
        catch (Exception ex) when (ex is System.Printing.PrintSystemException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Printing failed");
            ShowWarning(() => Strings.Msg_PrintFailed_Title, () => ex.Message);
        }
    }

    private bool CanShare() => HasPages && !IsBusy;

    /// <summary>Removes the mail files of earlier days: the mail program has long since read them.</summary>
    private void RemoveOldMailFiles()
    {
        if (!Directory.Exists(MailFolder)) return;
        foreach (var folder in Directory.EnumerateDirectories(MailFolder))
        {
            try
            {
                if (Directory.GetCreationTimeUtc(folder) < DateTime.UtcNow.AddDays(-1)) Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still open in a mail program; try again another day.
            }
        }
    }
}
