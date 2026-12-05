using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

// Where documents are saved and what they are called: the file name pattern, and saving straight
// into a folder without the save dialog.
public sealed partial class MainViewModel
{
    /// <summary>The file name pattern, e.g. <c>{docdate} {title}</c> (see <see cref="FileNameTemplate"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileNameExample))]
    public partial string FileNamePattern { get; set; } = FileNameTemplate.Default;

    /// <summary>Save (Ctrl+S) writes straight into <see cref="SaveFolder"/> instead of showing the save dialog.</summary>
    [ObservableProperty]
    public partial bool AutoSave { get; set; }

    /// <summary>The folder "save without asking" writes to.</summary>
    [ObservableProperty]
    public partial string SaveFolder { get; set; } = "";

    /// <summary>"For example: 2026-12-05 Invoice Example Ltd.pdf", so the pattern's effect is visible while typing.</summary>
    public string FileNameExample => Text.Format(Strings.Output_FileNameExample,
        FileNameTemplate.Build(FileNamePattern, new FileNameValues(DateTime.Now, DateOnly.FromDateTime(DateTime.Today), Strings.Output_ExampleTitle,
            Profile: SelectedProfileName), Strings.Save_FallbackTitle)
        // JPEG and PNG give one file per page, numbered from 1.
        + (Format.IsSingleFile() ? "" : "-1") + Format.Extension());

    /// <summary>Reads the remembered naming choices; called once at start-up.</summary>
    private void LoadNamingSettings()
    {
        FileNamePattern = string.IsNullOrWhiteSpace(_settings.FileNamePattern) ? FileNameTemplate.Default : _settings.FileNamePattern;
        AutoSave = _settings.AutoSave;
        SaveFolder = _settings.AutoSaveFolder is { Length: > 0 } folder
            ? folder
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    partial void OnFileNamePatternChanged(string value) => _settings.FileNamePattern = value;

    partial void OnAutoSaveChanged(bool value) => _settings.AutoSave = value;

    partial void OnSaveFolderChanged(string value) => _settings.AutoSaveFolder = value;

    /// <summary>Lets the user pick the folder for "save without asking".</summary>
    [RelayCommand]
    private void ChooseSaveFolder()
    {
        if (_dialogs.AskFolder(SaveFolder) is { } folder) SaveFolder = folder;
    }

    /// <summary>The folder to save in without asking, or null when it is gone (a USB stick that was removed).</summary>
    private string? AutoSaveFolder => AutoSave && Directory.Exists(SaveFolder) ? SaveFolder : null;

    /// <summary>
    /// <paramref name="name"/> in <paramref name="folder"/> with <paramref name="extension"/>, numbered
    /// "(2)", "(3)", … when a file of that name exists, a numbered set of that name exists
    /// ("Letter-01.jpg"), or the name was already planned in this save.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="name">The file name without extension.</param>
    /// <param name="extension">The extension with its dot.</param>
    /// <param name="taken">Paths already used in this save; the result is added.</param>
    private static string UniquePath(string folder, string name, string extension, ISet<string> taken)
    {
        var path = Path.Combine(folder, name + extension);
        for (var n = 2; File.Exists(path) || HasNumberedSet(path) || !taken.Add(path); n++)
            path = Path.Combine(folder, $"{name} ({n}){extension}");
        return path;
    }

    /// <summary>
    /// True when files of a numbered set for <paramref name="path"/> exist ("Letter-1.jpg" or
    /// "Letter-01.jpg"): JPEG and PNG write one file per page that way, and would replace them.
    /// </summary>
    private static bool HasNumberedSet(string path)
    {
        var folder = Path.GetDirectoryName(path);
        if (folder is null || !Directory.Exists(folder)) return false;
        var stem = Path.GetFileNameWithoutExtension(path) + "-";
        var extension = Path.GetExtension(path);
        return Directory.EnumerateFiles(folder, stem + "*" + extension).Any(file =>
        {
            var number = Path.GetFileNameWithoutExtension(file)[stem.Length..];
            return number.Length > 0 && number.All(char.IsAsciiDigit);
        });
    }
}
