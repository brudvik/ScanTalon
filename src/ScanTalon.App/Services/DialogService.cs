using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using WpfUiMessageBox = Wpf.Ui.Controls.MessageBox;
using WpfUiMessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace ScanTalon.App.Services;

public interface IDialogService
{
    string? AskSavePdfPath(string? folder, string suggestedName);

    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    void Open(string path);

    void ShowInFolder(string path);
}

internal sealed class DialogService : IDialogService
{
    public string? AskSavePdfPath(string? folder, string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Lagre som PDF",
            Filter = "PDF-dokument (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            FileName = suggestedName,
            InitialDirectory = folder is not null && Directory.Exists(folder)
                ? folder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        var box = new WpfUiMessageBox
        {
            Title = title,
            Content = message,
            PrimaryButtonText = confirmText,
            CloseButtonText = "Avbryt"
        };
        return await box.ShowDialogAsync() == WpfUiMessageBoxResult.Primary;
    }

    public void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public void ShowInFolder(string path) => Process.Start("explorer.exe", $"/select,\"{path}\"");
}
