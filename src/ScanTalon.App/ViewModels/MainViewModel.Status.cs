using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;

namespace ScanTalon.App.ViewModels;

// What the status bar shows beyond the scanner and progress, and the Help menu.
public sealed partial class MainViewModel
{
    /// <summary>Separates the parts of <see cref="SettingsSummary"/>; a symbol, so the same in every language.</summary>
    private const string SummarySeparator = " · ";

    /// <summary>True when the scanner's feeder scans both sides of a sheet in one pass.</summary>
    public bool HasDuplexFeeder => Capabilities?.Feeder?.SupportsDuplex == true;

    /// <summary>
    /// True for two-sided scanning in two passes (a one-sided feeder): the ribbon then offers
    /// "Front sides" and "Back sides" instead of "Scan".
    /// </summary>
    public bool IsDuplexMode => IsFeeder && IsDuplex && !HasDuplexFeeder;

    /// <summary>True for two-sided scanning in one pass: "Scan" then asks the feeder for both sides.</summary>
    public bool IsOnePassDuplex => IsFeeder && IsDuplex && HasDuplexFeeder;

    /// <summary>"Two-sided" for a two-sided feeder, "Two-sided (turn the stack)" for one that is not.</summary>
    public string DuplexToggleText => HasDuplexFeeder ? Strings.Duplex_ToggleOnePass : Strings.Duplex_Toggle;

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
                IsFeeder && IsDuplex ? Strings.Status_TwoSided : null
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
