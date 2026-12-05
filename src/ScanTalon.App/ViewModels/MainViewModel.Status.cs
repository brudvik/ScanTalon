using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;

namespace ScanTalon.App.ViewModels;

// What the status bar shows beyond the scanner and progress, and the Help menu.
public sealed partial class MainViewModel
{
    /// <summary>Separates the parts of <see cref="SettingsSummary"/>; a symbol, so the same in every language.</summary>
    private const string SummarySeparator = " · ";

    /// <summary>
    /// True when the feeder is set to two-sided: the ribbon then offers "Front sides" and
    /// "Back sides" instead of "Scan".
    /// </summary>
    public bool IsDuplexMode => IsFeeder && IsDuplex;

    /// <summary>
    /// The settings the next scan will use, in short: "Document feeder · A4 · Color · 300 dpi · two-sided".
    /// Shown in the status bar, so the choices stay visible while the left panel is scrolled or hidden.
    /// </summary>
    public string SettingsSummary
    {
        get
        {
            IEnumerable<string?> parts =
            [
                SelectedSource?.Text,
                SelectedSize?.Text,
                SelectedColorMode?.Text,
                SelectedResolution?.Text,
                IsDuplexMode ? Strings.Status_TwoSided : null
            ];
            return string.Join(SummarySeparator, parts.Where(p => !string.IsNullOrEmpty(p)));
        }
    }

    /// <summary>Opens the folder with the log file and settings, for troubleshooting.</summary>
    [RelayCommand]
    private void OpenLogFolder() => _dialogs.OpenFolder(SettingsStore.AppDataFolder);

    /// <summary>Shows the About dialog with the logo and version.</summary>
    [RelayCommand]
    private Task AboutAsync() => _dialogs.ShowAboutAsync();
}
