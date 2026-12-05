using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Localization;
using ScanTalon.App.Services;

namespace ScanTalon.App.ViewModels;

/// <summary>
/// Language and theme, chosen under View → Language and View → Theme.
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

    /// <summary>Creates the view model with the remembered choices ticked.</summary>
    public AppearanceViewModel(SettingsStore settingsStore, ThemeService themes)
    {
        _settings = settingsStore.Settings;
        _themes = themes;

        // The language names are written in their own language, as is customary.
        Languages =
        [
            new(new(AppLanguage.System, "Language_System"), SelectLanguage),
            new(new(AppLanguage.Norwegian, "Language_Norwegian"), SelectLanguage),
            new(new(AppLanguage.English, "Language_English"), SelectLanguage)
        ];
        Themes =
        [
            new(new(AppTheme.System, "Theme_System"), SelectTheme),
            new(new(AppTheme.Light, "Theme_Light"), SelectTheme),
            new(new(AppTheme.Dark, "Theme_Dark"), SelectTheme)
        ];

        SelectedLanguage = Tick(Languages, _settings.Language);
        SelectedTheme = Tick(Themes, _settings.Theme);
    }

    /// <summary>The language choices, for the View → Language submenu.</summary>
    public IReadOnlyList<ChoiceViewModel<AppLanguage>> Languages { get; }

    /// <summary>The theme choices, for the View → Theme submenu.</summary>
    public IReadOnlyList<ChoiceViewModel<AppTheme>> Themes { get; }

    /// <summary>The chosen language.</summary>
    public Option<AppLanguage> SelectedLanguage { get; private set; }

    /// <summary>The chosen theme; the window applies it when it opens.</summary>
    public Option<AppTheme> SelectedTheme { get; private set; }

    private void SelectLanguage(ChoiceViewModel<AppLanguage> choice)
    {
        SelectedLanguage = Tick(Languages, choice.Option.Value);
        _settings.Language = choice.Option.Value;
        Localizer.Instance.SetLanguage(choice.Option.Value);
    }

    private void SelectTheme(ChoiceViewModel<AppTheme> choice)
    {
        SelectedTheme = Tick(Themes, choice.Option.Value);
        _settings.Theme = choice.Option.Value;
        _themes.Apply(choice.Option.Value);
    }

    /// <summary>
    /// Ticks the item for <paramref name="value"/> and unticks the others; returns its option. Falls
    /// back to the first item ("same as Windows") for a value that is not in the list.
    /// </summary>
    private static Option<T> Tick<T>(IReadOnlyList<ChoiceViewModel<T>> choices, T value)
    {
        var chosen = choices.FirstOrDefault(c => EqualityComparer<T>.Default.Equals(c.Option.Value, value)) ?? choices[0];
        foreach (var choice in choices) choice.IsSelected = choice == chosen;
        return chosen.Option;
    }
}
