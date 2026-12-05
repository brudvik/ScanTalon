using ScanTalon.Domain.Documents;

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

    /// <summary>Shows the settings for control from other programs; null when the user cancelled.</summary>
    /// <param name="settings">The settings now, with the key readable.</param>
    /// <param name="newKey">Makes a new key, for "New key".</param>
    Task<RemoteSettings?> EditRemoteControlAsync(RemoteSettings settings, Func<string> newKey);

    /// <summary>Shows the log of documents handed on, with "Run again".</summary>
    Task ShowSaveActionLogAsync(ScanTalon.Application.Documents.Actions.SaveActionLog log, Func<ScanTalon.Application.Documents.Actions.SaveActionLogEntry, Task<string>> runAgain);

    /// <summary>Lets the user edit the actions after saving; returns them, or null when cancelled.</summary>
    /// <param name="actions">The actions now, with readable headers.</param>
    /// <param name="profileNames">The scan profiles, for the profile condition.</param>
    /// <param name="test">Runs an action with the last saved file and says what happened.</param>
    Task<IReadOnlyList<SaveAction>?> EditSaveActionsAsync(IReadOnlyList<SaveAction> actions, IReadOnlyList<string> profileNames, Func<SaveAction, Task<(string Text, string? Link)>> test);

    /// <summary>Shows the first-start guide, bound to <paramref name="viewModel"/>, until the user closes it.</summary>
    Task ShowSetupAsync(object viewModel);

    /// <summary>Shows the About dialog: logo, version and what the app does.</summary>
    Task ShowAboutAsync();
}

/// <summary>The settings for control from other programs.</summary>
/// <param name="Enabled">Whether the local API is on.</param>
/// <param name="Port">Its port on 127.0.0.1.</param>
/// <param name="Key">The key programs must send.</param>
public sealed record RemoteSettings(bool Enabled, int Port, string Key);
