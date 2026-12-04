using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Services;

namespace ScanTalon.App.ViewModels;

/// <summary>
/// Language and theme, chosen in the flyout behind the gear button in the title bar.
/// </summary>
/// <remarks>
/// Both start as "same as Windows". A change takes effect at once (no restart) and is remembered in
/// the settings. Language changes go through <see cref="Localizer"/>, which every text in the window
/// follows; theme changes go through <see cref="ThemeService"/>.
/// </remarks>
public sealed partial class AppearanceViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly ThemeService _themes;

    /// <summary>Creates the view model with the remembered choices selected.</summary>
    public AppearanceViewModel(SettingsStore settingsStore, ThemeService themes)
    {
        _settings = settingsStore.Settings;
        _themes = themes;
        SelectedLanguage = Languages.FirstOrDefault(l => l.Value == _settings.Language) ?? Languages[0];
        SelectedTheme = Themes.FirstOrDefault(t => t.Value == _settings.Theme) ?? Themes[0];
    }

    /// <summary>The language choices. The language names are written in their own language, as is customary.</summary>
    public IReadOnlyList<Option<AppLanguage>> Languages { get; } =
    [
        new(AppLanguage.System, "Language_System"),
        new(AppLanguage.Norwegian, "Language_Norwegian"),
        new(AppLanguage.English, "Language_English")
    ];

    /// <summary>The theme choices.</summary>
    public IReadOnlyList<Option<AppTheme>> Themes { get; } =
    [
        new(AppTheme.System, "Theme_System"),
        new(AppTheme.Light, "Theme_Light"),
        new(AppTheme.Dark, "Theme_Dark")
    ];

    /// <summary>The chosen language.</summary>
    [ObservableProperty]
    public partial Option<AppLanguage> SelectedLanguage { get; set; }

    /// <summary>The chosen theme.</summary>
    [ObservableProperty]
    public partial Option<AppTheme> SelectedTheme { get; set; }

    /// <summary>Whether the flyout with the choices is showing.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>Opens or closes the flyout.</summary>
    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    partial void OnSelectedLanguageChanged(Option<AppLanguage> value)
    {
        // The combo box briefly sets null while its items are rebuilt; ignore that.
        if (value is null) return;
        _settings.Language = value.Value;
        Localizer.Instance.SetLanguage(value.Value);
    }

    partial void OnSelectedThemeChanged(Option<AppTheme> value)
    {
        if (value is null) return;
        _settings.Theme = value.Value;
        _themes.Apply(value.Value);
    }
}
