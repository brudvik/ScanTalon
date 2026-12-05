using System.Diagnostics;
using System.IO;
using ScanTalon.App.Resources;
using ScanTalon.App.Views;
using ScanTalon.Domain.Documents;
using Microsoft.Win32;
using WpfUiMessageBox = Wpf.Ui.Controls.MessageBox;
using WpfUiMessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace ScanTalon.App.Services;

/// <summary>What the user chose in <see cref="IDialogService.ChooseAsync"/>.</summary>
public enum Choice
{
    /// <summary>Closed the dialog without choosing.</summary>
    None,

    /// <summary>The recommended action.</summary>
    Primary,

    /// <summary>The other action.</summary>
    Secondary
}

/// <summary>
/// Dialogs and shell actions the view models need, behind an interface so view models never
/// create windows themselves (and could be tested without a UI).
/// </summary>
public interface IDialogService
{
    /// <summary>Asks where to save the document.</summary>
    /// <param name="folder">Folder to start in; the Documents folder when null or gone.</param>
    /// <param name="suggestedName">File name to suggest, with the format's extension.</param>
    /// <param name="format">The format, which decides the file type filter.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    string? AskSavePath(string? folder, string suggestedName, DocumentFormat format);

    /// <summary>Asks where to save a file that is not the document itself, such as its text.</summary>
    /// <param name="title">The dialog's title.</param>
    /// <param name="filter">The file type filter, as for a Windows file dialog.</param>
    /// <param name="extension">The extension added when the user types none, e.g. ".txt".</param>
    /// <param name="folder">Folder to start in; the Documents folder when null or gone.</param>
    /// <param name="suggestedName">File name to suggest.</param>
    /// <returns>The chosen path, or null when the user cancelled.</returns>
    string? AskSaveFile(string title, string filter, string extension, string? folder, string suggestedName);

    /// <summary>Asks for one or more files to open.</summary>
    /// <param name="title">The dialog's title.</param>
    /// <param name="filter">The file type filter, as for a Windows file dialog.</param>
    /// <param name="folder">Folder to start in; the Documents folder when null or gone.</param>
    /// <param name="multiple">Whether several files may be picked.</param>
    /// <returns>The chosen files (empty when the user cancelled).</returns>
    IReadOnlyList<string> AskOpenFiles(string title, string filter, string? folder, bool multiple = true);

    /// <summary>Asks the user to choose between two actions, or neither.</summary>
    /// <param name="title">The dialog's title.</param>
    /// <param name="message">The question.</param>
    /// <param name="primary">The label of the recommended action.</param>
    /// <param name="secondary">The label of the other action.</param>
    /// <returns><see cref="Choice.Primary"/>, <see cref="Choice.Secondary"/>, or <see cref="Choice.None"/> when closed.</returns>
    Task<Choice> ChooseAsync(string title, string message, string primary, string secondary);

    /// <summary>Asks the user to type a short text, such as a name.</summary>
    /// <param name="title">The dialog's title.</param>
    /// <param name="prompt">What to type, shown above the box.</param>
    /// <param name="initial">Text already in the box.</param>
    /// <param name="confirmText">The label of the button that accepts.</param>
    /// <returns>The text, or null when the user cancelled.</returns>
    Task<string?> AskTextAsync(string title, string prompt, string initial, string confirmText);

    /// <summary>Asks for a folder.</summary>
    /// <param name="folder">Folder to start in; the Documents folder when null or gone.</param>
    /// <returns>The chosen folder, or null when the user cancelled.</returns>
    string? AskFolder(string? folder);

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

    /// <summary>Lets the user edit the archive rules.</summary>
    /// <param name="rules">The rules now.</param>
    /// <returns>The edited rules, or null when the user cancelled.</returns>
    Task<IReadOnlyList<ArchiveRule>?> EditArchiveRulesAsync(IReadOnlyList<ArchiveRule> rules);

    /// <summary>Lets the user edit the actions after saving; returns them, or null when cancelled.</summary>
    /// <param name="actions">The actions now, with readable headers.</param>
    /// <param name="profileNames">The scan profiles, for the profile condition.</param>
    /// <param name="test">Runs an action with the last saved file and says what happened.</param>
    Task<IReadOnlyList<SaveAction>?> EditSaveActionsAsync(IReadOnlyList<SaveAction> actions, IReadOnlyList<string> profileNames, Func<SaveAction, Task<string>> test);

    /// <summary>Shows the first-start guide, bound to <paramref name="viewModel"/>, until the user closes it.</summary>
    Task ShowSetupAsync(object viewModel);

    /// <summary>Shows the About dialog: logo, version and what the app does.</summary>
    Task ShowAboutAsync();
}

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
    public async Task<IReadOnlyList<SaveAction>?> EditSaveActionsAsync(IReadOnlyList<SaveAction> actions, IReadOnlyList<string> profileNames, Func<SaveAction, Task<string>> test)
    {
        var content = new SaveActionsContent(actions, profileNames, test);
        return await ShowEditorAsync(Strings.Actions_Title, content, 820) ? content.Actions : null;
    }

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
