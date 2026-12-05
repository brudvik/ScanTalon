using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;

namespace ScanTalon.App.ViewModels;

// Scan profiles: one click sets up a kind of job ("Receipt", "Photo", or one the user saved). The
// selection follows the settings: when they no longer match a profile, it shows "Custom".
public sealed partial class MainViewModel
{
    /// <summary>The settings a profile holds; a change to any of them may mean the profile no longer applies.</summary>
    private static readonly HashSet<string> ProfileProperties =
    [
        nameof(SelectedSource), nameof(SelectedColorMode), nameof(SelectedResolution), nameof(SelectedIntent), nameof(SelectedSize),
        nameof(IsDuplex), nameof(Straighten), nameof(RemoveBlankPages), nameof(SearchablePdf), nameof(CutOutPhotos),
        nameof(SelectedFormat), nameof(SelectedQuality), nameof(SelectedSplitMode), nameof(FileNamePattern)
    ];

    /// <summary>The item shown when the settings match no profile; choosing it changes nothing.</summary>
    private static readonly Option<ScanProfile?> CustomProfile = new(null, "Profile_Custom");

    /// <summary>True while a profile is being applied, so the changes it makes do not switch the selection to "Custom".</summary>
    private bool _applyingProfile;

    /// <summary>The built-in profiles, the user's own, and "Custom".</summary>
    public ObservableCollection<Option<ScanProfile?>> Profiles { get; } = [];

    /// <summary>The profile the settings match, or <see cref="CustomProfile"/>.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteProfileCommand))]
    public partial Option<ScanProfile?>? SelectedProfile { get; set; }

    /// <summary>The selected profile's name for the <c>{profile}</c> placeholder; null when the settings are custom.</summary>
    private string? SelectedProfileName => SelectedProfile?.Value is not null ? SelectedProfile.Text : null;

    /// <summary>Fills the list and selects the profile the current settings match; called once at start-up.</summary>
    private void InitializeProfiles()
    {
        RebuildProfiles();
        SelectMatchingProfile();
        PropertyChanged += OnSettingChangedForProfile;
    }

    /// <summary>Rebuilds <see cref="Profiles"/> from the built-in ones and the user's saved ones.</summary>
    private void RebuildProfiles()
    {
        Profiles.Clear();
        foreach (var profile in ScanProfile.BuiltIn.Concat(_settings.Profiles))
            Profiles.Add(new Option<ScanProfile?>(profile, profile.NameKey, profile.Name));
        Profiles.Add(CustomProfile);
        RebuildPanelChoices();
    }

    private void OnSettingChangedForProfile(object? sender, PropertyChangedEventArgs e)
    {
        if (!_applyingProfile && e.PropertyName is { } name && ProfileProperties.Contains(name)) SelectMatchingProfile();
    }

    /// <summary>Selects the first profile the settings match (keeping the current one when it still does), or "Custom".</summary>
    private void SelectMatchingProfile()
    {
        _applyingProfile = true;
        try
        {
            SelectedProfile = SelectedProfile?.Value is { } current && Matches(current)
                ? SelectedProfile
                : Profiles.FirstOrDefault(p => p.Value is { } profile && Matches(profile)) ?? CustomProfile;
        }
        finally
        {
            _applyingProfile = false;
        }
        OnPropertyChanged(nameof(FileNameExample)); // {profile}
    }

    partial void OnSelectedProfileChanged(Option<ScanProfile?>? value)
    {
        if (!_applyingProfile && value?.Value is { } profile) Apply(profile);
    }

    /// <summary>True when the settings are what <paramref name="profile"/> sets, as far as this scanner can do it.</summary>
    private bool Matches(ScanProfile profile) =>
        (!Sources.Any(s => s.Value == profile.Source) || SelectedSource?.Value == profile.Source)
        && (!ColorModes.Any(c => c.Value == profile.ColorMode) || SelectedColorMode?.Value == profile.ColorMode)
        && (Resolutions.Count == 0 || SelectedResolution?.Value == Nearest(profile.Resolution))
        && (!Sizes.Any(s => s.Key == profile.PaperSize) || SelectedSize?.Key == profile.PaperSize)
        && SelectedIntent?.Value == profile.Intent
        && (!IsFeeder || IsDuplex == profile.Duplex)
        && Straighten == profile.Straighten
        && (!IsFeeder || RemoveBlankPages == profile.RemoveBlankPages)
        && (IsFeeder || CutOutPhotos == profile.CutOutPhotos)
        && (!HasOcr || SearchablePdf == profile.SearchablePdf)
        && Format == profile.Format
        && Quality == profile.Quality
        && Split == profile.Split
        && FileNamePattern == profile.FileNamePattern;

    /// <summary>The scanner's resolution closest to <paramref name="dpi"/>.</summary>
    private int Nearest(int dpi) => Resolutions.MinBy(r => Math.Abs(r.Value - dpi))?.Value ?? dpi;

    /// <summary>Sets every choice the profile holds; what the scanner cannot do falls back to the nearest it can.</summary>
    private void Apply(ScanProfile profile)
    {
        _applyingProfile = true;
        try
        {
            // The remembered values first: choosing the source rebuilds the lists from them.
            _settings.ColorMode = profile.ColorMode;
            _settings.Resolution = profile.Resolution;
            _settings.PaperSize = profile.PaperSize;
            SelectedSource = Sources.FirstOrDefault(s => s.Value == profile.Source) ?? SelectedSource;
            _settings.Source = profile.Source; // also when not connected, so it applies once a scanner is
            SelectedColorMode = ColorModes.FirstOrDefault(c => c.Value == profile.ColorMode) ?? SelectedColorMode;
            SelectedResolution = Resolutions.FirstOrDefault(r => r.Value == Nearest(profile.Resolution)) ?? SelectedResolution;
            SelectedSize = Sizes.FirstOrDefault(s => s.Key == profile.PaperSize) ?? SelectedSize;
            SelectedIntent = Intents.FirstOrDefault(i => i.Value == profile.Intent) ?? SelectedIntent;
            IsDuplex = profile.Duplex;
            Straighten = profile.Straighten;
            RemoveBlankPages = profile.RemoveBlankPages;
            SearchablePdf = profile.SearchablePdf;
            CutOutPhotos = profile.CutOutPhotos;
            SelectedFormat = Formats.FirstOrDefault(f => f.Value == profile.Format) ?? SelectedFormat;
            SelectedQuality = Qualities.FirstOrDefault(q => q.Value == profile.Quality) ?? SelectedQuality;
            SelectedSplitMode = SplitModes.FirstOrDefault(s => s.Value == profile.Split) ?? SelectedSplitMode;
            FileNamePattern = profile.FileNamePattern;
        }
        finally
        {
            _applyingProfile = false;
        }
        OnPropertyChanged(nameof(FileNameExample));
    }

    /// <summary>Saves the current choices as a profile under a name the user gives; the same name replaces it.</summary>
    [RelayCommand]
    private async Task SaveProfileAsync()
    {
        var suggested = SelectedProfile?.Value is { IsBuiltIn: false } own ? own.Name : "";
        var name = (await _dialogs.AskTextAsync(Strings.Profile_Save_Title, Strings.Profile_Save_Prompt, suggested, Strings.Profile_Save_Button))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (Profiles.Any(p => p.Value is { IsBuiltIn: true } && string.Equals(p.Text, name, StringComparison.CurrentCultureIgnoreCase)))
        {
            // Two entries with the same name in the list could not be told apart.
            ShowWarning(() => Strings.Profile_NameTaken_Title, () => Text.Format(Strings.Profile_NameTaken, name));
            return;
        }

        var profile = CurrentAsProfile(name);
        _settings.Profiles.RemoveAll(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
        _settings.Profiles.Add(profile);

        _applyingProfile = true;
        try
        {
            RebuildProfiles();
            SelectedProfile = Profiles.First(p => p.Value == profile);
        }
        finally
        {
            _applyingProfile = false;
        }
        ShowSuccess(() => Strings.Profile_Saved_Title, () => Text.Format(Strings.Profile_Saved, name));
    }

    /// <summary>Deletes the selected profile after asking; built-in profiles cannot be deleted.</summary>
    [RelayCommand(CanExecute = nameof(CanDeleteProfile))]
    private async Task DeleteProfileAsync()
    {
        if (SelectedProfile?.Value is not { IsBuiltIn: false } profile) return;
        if (!await _dialogs.ConfirmAsync(Strings.Profile_Delete_Title, Text.Format(Strings.Profile_Delete_Confirm, profile.Name), Strings.Profile_Delete_Button))
            return;

        _settings.Profiles.Remove(profile);
        _applyingProfile = true;
        try
        {
            RebuildProfiles();
            SelectedProfile = CustomProfile;
        }
        finally
        {
            _applyingProfile = false;
        }
        SelectMatchingProfile();
    }

    private bool CanDeleteProfile() => SelectedProfile?.Value is { IsBuiltIn: false };

    /// <summary>The current choices as a profile named <paramref name="name"/>: to save them, or to put them back after a scan with another profile.</summary>
    private ScanProfile CurrentAsProfile(string name) => new(name, null,
        SelectedSource?.Value ?? _settings.Source, SelectedColorMode?.Value ?? _settings.ColorMode,
        SelectedResolution?.Value ?? _settings.Resolution, SelectedIntent?.Value ?? _settings.Intent,
        SelectedSize is { IsSelection: false } size ? size.Key : _settings.PaperSize,
        IsDuplex, Straighten, RemoveBlankPages, SearchablePdf, CutOutPhotos, Format, Quality, Split, FileNamePattern);
}
