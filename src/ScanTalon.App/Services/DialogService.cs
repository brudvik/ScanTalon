using System.Diagnostics;
using System.IO;
using ScanTalon.App.Resources;
using ScanTalon.App.Views;
using ScanTalon.Domain.Documents;
using Microsoft.Win32;
using WpfUiMessageBox = Wpf.Ui.Controls.MessageBox;
using WpfUiMessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace ScanTalon.App.Services;


/// <summary>The real dialogs: the Windows save dialog and WPF-UI's message box, which matches the app's look.</summary>
internal sealed class DialogService : IDialogService
{
    /// <inheritdoc />
    public string? AskSavePath(string? folder, string suggestedName, DocumentFormat format)
    {
        var dialog = new SaveFileDialog
        {
            Title = Strings.Dialog_SavePdf_Title,
            Filter = format switch
            {
                DocumentFormat.Jpeg => Strings.Dialog_Filter_Jpeg,
                DocumentFormat.Png => Strings.Dialog_Filter_Png,
                DocumentFormat.Tiff => Strings.Dialog_Filter_Tiff,
                _ => Strings.Dialog_Filter_Pdf
            },
            DefaultExt = format.Extension(),
            AddExtension = true,
            FileName = suggestedName,
            InitialDirectory = folder is not null && Directory.Exists(folder)
                ? folder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? AskSaveFile(string title, string filter, string extension, string? folder, string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            DefaultExt = extension,
            AddExtension = true,
            FileName = suggestedName,
            InitialDirectory = folder is not null && Directory.Exists(folder)
                ? folder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> AskOpenFiles(string title, string filter, string? folder, bool multiple = true)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            Multiselect = multiple,
            InitialDirectory = folder is not null && Directory.Exists(folder)
                ? folder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    /// <inheritdoc />
    public string? AskFolder(string? folder)
    {
        var dialog = new OpenFolderDialog
        {
            Title = Strings.Dialog_ChooseFolder_Title,
            InitialDirectory = folder is not null && Directory.Exists(folder)
                ? folder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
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
    public async Task<Choice> ChooseAsync(string title, string message, string primary, string secondary)
    {
        var box = new WpfUiMessageBox
        {
            Title = title,
            Content = message,
            PrimaryButtonText = primary,
            SecondaryButtonText = secondary,
            IsSecondaryButtonEnabled = true,
            CloseButtonText = Strings.Common_NotNow
        };
        return await box.ShowDialogAsync() switch
        {
            WpfUiMessageBoxResult.Primary => Choice.Primary,
            WpfUiMessageBoxResult.Secondary => Choice.Secondary,
            _ => Choice.None
        };
    }

    /// <inheritdoc />
    public async Task<string?> AskTextAsync(string title, string prompt, string initial, string confirmText)
    {
        var box = new Wpf.Ui.Controls.TextBox { Text = initial, MinWidth = 320 };
        var content = new System.Windows.Controls.StackPanel();
        content.Children.Add(new System.Windows.Controls.TextBlock { Text = prompt, TextWrapping = System.Windows.TextWrapping.Wrap, Margin = new System.Windows.Thickness(0, 0, 0, 8) });
        content.Children.Add(box);
        var dialog = new WpfUiMessageBox
        {
            Title = title,
            Content = content,
            PrimaryButtonText = confirmText,
            CloseButtonText = Strings.Common_Cancel
        };
        dialog.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return await dialog.ShowDialogAsync() == WpfUiMessageBoxResult.Primary ? box.Text : null;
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
    public async Task<IReadOnlyList<ArchiveRule>?> EditArchiveRulesAsync(IReadOnlyList<ArchiveRule> rules)
    {
        var content = new ArchiveRulesContent(rules);
        return await ShowEditorAsync(Strings.Archive_Title, content, 680) ? content.Rules : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SaveAction>?> EditSaveActionsAsync(IReadOnlyList<SaveAction> actions, IReadOnlyList<string> profileNames, Func<SaveAction, Task<(string Text, string? Link)>> test)
    {
        var content = new SaveActionsContent(actions, profileNames, test);
        return await ShowEditorAsync(Strings.Actions_Title, content, 820) ? content.Actions : null;
    }

    /// <inheritdoc />
    public async Task<RemoteSettings?> EditRemoteControlAsync(RemoteSettings settings, Func<string> newKey)
    {
        var content = new RemoteControlContent(settings, newKey);
        return await ShowEditorAsync(Strings.Remote_Title, content, 640) ? content.Settings : null;
    }

    /// <inheritdoc />
    public async Task ShowSaveActionLogAsync(ScanTalon.Application.Documents.Actions.SaveActionLog log, Func<ScanTalon.Application.Documents.Actions.SaveActionLogEntry, Task<string>> runAgain) =>
        await new WpfUiMessageBox
        {
            Title = Strings.Log_Title, Content = new SaveActionLogContent(log, runAgain), CloseButtonText = Strings.Common_Close, MinWidth = 920
        }.ShowDialogAsync();

    /// <summary>Shows an editor with Save and Cancel; true when the user saved.</summary>
    private static async Task<bool> ShowEditorAsync(string title, object content, double minWidth) =>
        await new WpfUiMessageBox
        {
            Title = title, Content = content, PrimaryButtonText = Strings.Common_Save, CloseButtonText = Strings.Common_Cancel, MinWidth = minWidth
        }.ShowDialogAsync() == WpfUiMessageBoxResult.Primary;

    /// <inheritdoc />
    public async Task ShowSetupAsync(object viewModel)
    {
        var box = new WpfUiMessageBox
        {
            Title = Strings.Setup_Title, Content = new SetupContent { DataContext = viewModel },
            CloseButtonText = Strings.Setup_Done, MinWidth = 540
        };
        await box.ShowDialogAsync();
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
