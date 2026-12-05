using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

// Filing documents by kind and sender: the archive rules, the folders ScanTalon learns from where the
// user saves, and where each file of a save goes because of them.
public sealed partial class MainViewModel
{
    /// <summary>File saved documents by the archive rules, in sub-folders of the save folder.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ArchiveSummary))]
    public partial bool UseArchiveRules { get; set; }

    /// <summary>"3 rules", or "No rules yet" while there are none.</summary>
    public string ArchiveSummary => Localization.Text.Plural(
        _settings.ArchiveRules.Count, Resources.Strings.Archive_NoRules, Resources.Strings.Archive_RulesOne, Resources.Strings.Archive_RulesMany);

    partial void OnUseArchiveRulesChanged(bool value) => _settings.UseArchiveRules = value;

    /// <summary>The text is read when saving to file by the rules, even when the name pattern does not need it.</summary>
    private bool ArchiveReadsText => UseArchiveRules && HasOcr;

    /// <summary>Opens the archive rules for editing.</summary>
    [RelayCommand]
    private async Task EditArchiveRulesAsync()
    {
        if (await _dialogs.EditArchiveRulesAsync(_settings.ArchiveRules) is not { } rules) return;
        _settings.ArchiveRules = rules.ToList();
        if (rules.Count > 0) UseArchiveRules = true;
        OnPropertyChanged(nameof(ArchiveSummary));
    }

    /// <summary>
    /// The folder a file of the save goes in when saving without asking: the folder of the archive rule
    /// for its kind and sender, created when needed, or else <paramref name="folder"/> itself.
    /// </summary>
    /// <param name="part">The planned file, with what was read from its first page.</param>
    /// <param name="folder">The save folder.</param>
    private string ArchiveFolder(SavePart part, string folder)
    {
        if (RuleFolder(part, folder) is not { } target) return folder;
        try
        {
            Directory.CreateDirectory(target);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A folder that cannot be made (no access, a drive that is gone): the file is still saved, in the save folder.
            _logger.LogWarning(ex, "The folder {Folder} cannot be made; saving in {SaveFolder}", target, folder);
            return folder;
        }
    }

    /// <summary>Where the save dialog opens for <paramref name="part"/>: its rule's folder when that exists, else the folder used last.</summary>
    private string? DialogFolder(SavePart part) =>
        RuleFolder(part, SaveFolder) is { } target && Directory.Exists(target) ? target : _settings.SaveFolder;

    /// <summary>The folder of the rule for <paramref name="part"/>, or null when no rule applies (or rules are off).</summary>
    private string? RuleFolder(SavePart part, string folder)
    {
        // A step before saving that named a folder decides: a full path on a drive, or one under the save folder.
        if (part.Folder is { } given)
        {
            if (HookFolder.Resolve(given, folder) is { } resolved) return resolved;
            _logger.LogWarning("The folder {Folder} from a step before saving cannot be used", given);
        }
        if (!UseArchiveRules || part.Insights is not { } insights) return null;
        if (ArchiveRules.Find(_settings.ArchiveRules, insights.Kind, insights.Sender) is not { } rule) return null;
        try
        {
            return ArchiveRules.FolderFor(rule, folder, insights.Kind, insights.Sender,
                insights.Date ?? DateOnly.FromDateTime(DateTime.Today));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            // A rule with a folder Windows cannot use: save in the save folder instead of failing the save.
            return null;
        }
    }

    /// <summary>
    /// Remembers where the user saved a document from a sender through the save dialog, so the next one
    /// from the same sender is filed there too (see <see cref="ArchiveRules.Learn"/>).
    /// </summary>
    /// <param name="part">The saved file, with its sender.</param>
    /// <param name="path">Where the user saved it.</param>
    private void LearnArchiveFolder(SavePart part, string path)
    {
        if (!UseArchiveRules || part.Insights is not { } insights || Path.GetDirectoryName(path) is not { } folder) return;
        if (!Directory.Exists(SaveFolder)) return;
        var learned = ArchiveRules.Learn(_settings.ArchiveRules, insights.Sender, insights.Kind, folder, SaveFolder);
        if (ReferenceEquals(learned, _settings.ArchiveRules)) return;
        _settings.ArchiveRules = learned.ToList();
        OnPropertyChanged(nameof(ArchiveSummary));
    }
}
