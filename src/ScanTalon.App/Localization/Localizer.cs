using System.ComponentModel;
using System.Globalization;
using ScanTalon.App.Resources;

namespace ScanTalon.App.Localization;

/// <summary>The languages the user can choose between.</summary>
public enum AppLanguage
{
    /// <summary>Follow the Windows display language: Norwegian for Norwegian Windows, otherwise English.</summary>
    System,

    /// <summary>Norwegian (written standard nb, "bokmal").</summary>
    Norwegian,

    /// <summary>English.</summary>
    English
}

/// <summary>
/// Holds the current user-interface language and hands out texts in it.
/// </summary>
/// <remarks>
/// <para>
/// There is one instance (<see cref="Instance"/>) so XAML can bind to it: <see cref="TrExtension"/>
/// binds a property to <c>Localizer.Instance[key]</c>. Changing the language raises
/// <see cref="PropertyChanged"/> for the indexer, so every such binding fetches its text again and the
/// window switches language on the spot, without a restart.
/// </para>
/// <para>
/// Only the UI culture is changed. The formatting culture (<see cref="CultureInfo.CurrentCulture"/>:
/// decimal comma, date order) stays as the user set it up in Windows, also when they choose English.
/// </para>
/// </remarks>
public sealed class Localizer : INotifyPropertyChanged
{
    /// <summary>The Windows display language, captured before the app changes the UI culture.</summary>
    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    // Declared before Instance on purpose: static fields are initialized in order, and the
    // constructor of Instance already needs these.
    private static readonly CultureInfo Norwegian = CultureInfo.GetCultureInfo("nb-NO");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    private Localizer()
    {
        Culture = Resolve(AppLanguage.System);
    }

    /// <summary>The instance XAML and code share.</summary>
    public static Localizer Instance { get; } = new();

    /// <summary>The culture texts are currently given in (nb-NO or en).</summary>
    public CultureInfo Culture { get; private set; }

    /// <summary>The text for <paramref name="key"/> in the current language; <c>[key]</c> when missing, so a gap is visible rather than silent.</summary>
    public string this[string key] => Strings.ResourceManager.GetString(key, Culture) ?? $"[{key}]";

    /// <summary>Raised after the language changed, for view models whose texts are built in code.</summary>
    public event EventHandler? LanguageChanged;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Switches the whole user interface to <paramref name="language"/>.</summary>
    public void SetLanguage(AppLanguage language)
    {
        var culture = Resolve(language);
        var changed = !Equals(culture, Culture);
        Culture = culture;

        // The generated Strings class, resource lookups on other threads and new threads all follow along.
        Strings.Culture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        if (!changed) return;

        // "Item[]" is the name WPF listens to for indexer bindings.
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The culture for a language choice; <see cref="AppLanguage.System"/> maps Norwegian Windows (nb, nn, no) to nb and everything else to English.</summary>
    public static CultureInfo Resolve(AppLanguage language) => language switch
    {
        AppLanguage.Norwegian => Norwegian,
        AppLanguage.English => English,
        _ => SystemCulture.TwoLetterISOLanguageName is "nb" or "nn" or "no" ? Norwegian : English
    };
}
