using System.Diagnostics;
using System.IO;
using ScanTalon.App.Resources;
using ScanTalon.App.Views;
using Microsoft.Win32;
using WpfUiMessageBox = Wpf.Ui.Controls.MessageBox;
using WpfUiMessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace ScanTalon.App.Services;

/// <summary>
/// Dialogs and shell actions the view models need, behind an interface so view models never
/// create windows themselves (and could be tested without a UI).
/// </summary>
public interface IDialogService
{
    /// <summary>Asks where to save a PDF.</summary>
    /// <param name="folder">Folder to start in; the Documents folder when null or gone.</param>
    /// <param name="suggestedName">File name to suggest.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    string? AskSavePdfPath(string? folder, string suggestedName);

    /// <summary>Asks the user to confirm something that cannot be undone.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">The question.</param>
    /// <param name="confirmText">Text of the button that goes ahead, e.g. "Discard".</param>
    /// <returns>True when the user chose <paramref name="confirmText"/>.</returns>
    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    /// <summary>Opens a file with its default program.</summary>
    void Open(string path);

    /// <summary>Opens Explorer with the file selected.</summary>
    void ShowInFolder(string path);

    /// <summary>Opens a folder in Explorer.</summary>
    void OpenFolder(string path);

    /// <summary>Shows the About dialog: logo, version and what the app does.</summary>
    Task ShowAboutAsync();
}

/// <summary>The real dialogs: the Windows save dialog and WPF-UI's message box, which matches the app's look.</summary>
internal sealed class DialogService : IDialogService
{
    /// <inheritdoc />
    public string? AskSavePdfPath(string? folder, string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Title = Strings.Dialog_SavePdf_Title,
            Filter = Strings.Dialog_PdfFilter,
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = suggestedName,
            InitialDirectory = folder is not null && Directory.Exists(folder)
                ? folder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public async Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        var box = new WpfUiMessageBox
        {
            Title = title,
            Content = message,
            PrimaryButtonText = confirmText,
            CloseButtonText = Strings.Common_Cancel
        };
        return await box.ShowDialogAsync() == WpfUiMessageBoxResult.Primary;
    }

    /// <inheritdoc />
    public void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    /// <inheritdoc />
    public void ShowInFolder(string path) => Process.Start("explorer.exe", $"/select,\"{path}\"");

    /// <inheritdoc />
    public void OpenFolder(string path)
    {
        Directory.CreateDirectory(path); // nothing may have been written there yet
        Process.Start("explorer.exe", $"\"{path}\"");
    }

    /// <inheritdoc />
    public async Task ShowAboutAsync()
    {
        // WPF-UI's message box keeps the dialog in the app's Fluent look; the content is a small view.
        var box = new WpfUiMessageBox
        {
            Title = Strings.About_Title,
            Content = new AboutContent(),
            CloseButtonText = Strings.Common_Close,
            MinWidth = 460
        };
        await box.ShowDialogAsync();
    }
}
