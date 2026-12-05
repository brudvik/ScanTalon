using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ScanTalon.App.Services;

/// <summary>The color themes the user can choose between.</summary>
public enum AppTheme
{
    /// <summary>Follow the Windows light/dark setting, also when it changes while the app runs.</summary>
    System,

    /// <summary>Always light.</summary>
    Light,

    /// <summary>Always dark.</summary>
    Dark
}

/// <summary>
/// Applies the chosen theme and accent color to the app with WPF-UI's theme managers.
/// </summary>
/// <remarks>
/// <para>
/// With <see cref="AppTheme.System"/> a <see cref="SystemThemeWatcher"/> follows Windows when the user
/// switches between light and dark there. A fixed choice stops the watcher, or it would switch the
/// app back at the next Windows theme change.
/// </para>
/// <para>
/// Accent: the app uses the Windows accent color, except when that is grey (a common choice).
/// A grey accent makes the primary buttons look disabled, so the ScanTalon brand blue is used instead.
/// </para>
/// <para>
/// Every theme change also swaps the brand pictures for the variant made for the new background
/// (see <see cref="BrandImages"/>).
/// </para>
/// </remarks>
public sealed class ThemeService
{
    /// <summary>The brand's accent for light backgrounds (#087DAB), used when the user's accent is grey.</summary>
    private static readonly Color BrandBlue = Color.FromRgb(0x08, 0x7D, 0xAB);

    private Window? _window;
    private bool _watching;

    /// <summary>Re-applies the brand accent and pictures whenever the theme changes, also when the watcher switches it.</summary>
    public ThemeService()
    {
        // The accent's light and dark variants depend on the theme, so a grey-accent user would keep the
        // variants of the previous theme after a Windows light/dark switch without this.
        ApplicationThemeManager.Changed += (theme, _) =>
        {
            if (IsGreyish(SystemParameters.WindowGlassColor)) ApplicationAccentColorManager.Apply(BrandBlue, theme);
            BrandImages.Apply(theme);
        };
    }

    /// <summary>Applies <paramref name="theme"/> to the whole app; <paramref name="window"/> gets the Mica backdrop.</summary>
    public void Apply(AppTheme theme, Window window)
    {
        _window = window;
        var useSystemAccent = !IsGreyish(SystemParameters.WindowGlassColor);

        if (theme == AppTheme.System)
        {
            ApplicationThemeManager.ApplySystemTheme(updateAccent: useSystemAccent);
            if (!_watching)
            {
                SystemThemeWatcher.Watch(window, WindowBackdropType.Mica, updateAccents: useSystemAccent);
                _watching = true;
            }
        }
        else
        {
            if (_watching)
            {
                SystemThemeWatcher.UnWatch(window);
                _watching = false;
            }
            var appTheme = theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
            ApplicationThemeManager.Apply(appTheme, WindowBackdropType.Mica, updateAccent: useSystemAccent);
        }

        if (!useSystemAccent)
            ApplicationAccentColorManager.Apply(BrandBlue, ApplicationThemeManager.GetAppTheme());
        // The Changed event does not fire when the theme stays the same, e.g. at start-up.
        BrandImages.Apply(ApplicationThemeManager.GetAppTheme());
    }

    /// <summary>Applies <paramref name="theme"/> to the window given earlier; does nothing before the window exists.</summary>
    public void Apply(AppTheme theme)
    {
        if (_window is not null) Apply(theme, _window);
    }

    /// <summary>
    /// Watches Windows again after a close of the window was cancelled: the watcher unhooks itself when
    /// the window starts closing, also when the close is then cancelled (unsaved pages).
    /// </summary>
    public void ResumeAfterCancelledClose()
    {
        if (!_watching || _window is null) return;
        try
        {
            SystemThemeWatcher.UnWatch(_window);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            // Already unhooked; that is what we expected.
        }
        SystemThemeWatcher.Watch(_window, WindowBackdropType.Mica, updateAccents: !IsGreyish(SystemParameters.WindowGlassColor));
    }

    /// <summary>True for colors with little saturation (greys, black and white).</summary>
    private static bool IsGreyish(Color color)
    {
        var max = Math.Max(color.R, Math.Max(color.G, color.B));
        var min = Math.Min(color.R, Math.Min(color.G, color.B));
        return max == 0 || (max - min) / (double)max < 0.25;
    }
}
