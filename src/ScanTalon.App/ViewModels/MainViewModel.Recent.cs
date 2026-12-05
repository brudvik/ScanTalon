using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;

namespace ScanTalon.App.ViewModels;

// The files saved last, listed in File -> Recent files so a document just saved is one click away.
public sealed partial class MainViewModel
{
    /// <summary>How many files the list keeps.</summary>
    private const int MaxRecentFiles = 8;

    /// <summary>The files saved last, newest first (full paths).</summary>
    public ObservableCollection<string> RecentFiles { get; } = [];

    /// <summary>The items of File → Recent files: one per file, then "Clear the list".</summary>
    public IReadOnlyList<RecentMenuItem> RecentMenu =>
    [
        .. RecentFiles.Select(p => new RecentMenuItem(Path.GetFileName(p), p, OpenRecentFileCommand, p)),
        new RecentMenuItem(Strings.Menu_ClearRecent, null, ClearRecentFilesCommand, null)
    ];

    /// <summary>True when there is anything in <see cref="RecentFiles"/>; the submenu is greyed out otherwise.</summary>
    public bool HasRecentFiles => RecentFiles.Count > 0;

    /// <summary>Shows the remembered list, leaving out files that were deleted or moved since.</summary>
    private void LoadRecentFiles()
    {
        foreach (var path in _settings.RecentFiles.Where(File.Exists).Take(MaxRecentFiles)) RecentFiles.Add(path);
        StoreRecentFiles();
    }

    /// <summary>Puts a saved file at the top of the list.</summary>
    private void AddRecentFile(string path)
    {
        var existing = RecentFiles.FirstOrDefault(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) RecentFiles.Remove(existing);
        RecentFiles.Insert(0, path);
        while (RecentFiles.Count > MaxRecentFiles) RecentFiles.RemoveAt(RecentFiles.Count - 1);
        StoreRecentFiles();
    }

    /// <summary>Opens a file from the list with its own program; one that is gone is taken off the list.</summary>
    [RelayCommand]
    private void OpenRecentFile(string? path)
    {
        if (path is null) return;
        if (File.Exists(path))
        {
            _dialogs.Open(path);
            return;
        }
        RecentFiles.Remove(path);
        StoreRecentFiles();
        ShowWarning(() => Strings.Msg_RecentGone_Title, () => Path.GetFileName(path));
    }

    /// <summary>Empties the list.</summary>
    [RelayCommand(CanExecute = nameof(HasRecentFiles))]
    private void ClearRecentFiles()
    {
        RecentFiles.Clear();
        StoreRecentFiles();
    }

    private void StoreRecentFiles()
    {
        _settings.RecentFiles = RecentFiles.ToList();
        OnPropertyChanged(nameof(HasRecentFiles));
        OnPropertyChanged(nameof(RecentMenu));
        ClearRecentFilesCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>One item of File → Recent files.</summary>
/// <param name="Header">The file name, or the "Clear the list" text.</param>
/// <param name="ToolTip">The full path; null for "Clear the list".</param>
/// <param name="Command">What clicking does.</param>
/// <param name="Parameter">The path to open; null for "Clear the list".</param>
public sealed record RecentMenuItem(string Header, string? ToolTip, System.Windows.Input.ICommand Command, string? Parameter);
