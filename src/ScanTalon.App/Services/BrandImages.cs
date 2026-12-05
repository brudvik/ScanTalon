using System.Windows;
using System.Windows.Media.Imaging;
using Wpf.Ui.Appearance;

namespace ScanTalon.App.Services;

/// <summary>
/// Puts the brand pictures that suit the current theme into the application resources, so views can
/// show them with <c>{DynamicResource BrandMark}</c> and <c>{DynamicResource BrandLogo}</c>.
/// </summary>
/// <remarks>
/// The artwork comes in two variants: pale talons and wordmark for dark backgrounds, navy ones for
/// light backgrounds. A dynamic resource that is replaced on every theme change lets each view follow
/// the theme without knowing about it. The images are frozen, so they are decoded once per variant and
/// can be shared by any number of elements.
/// </remarks>
public static class BrandImages
{
    /// <summary>Resource key of the square mark (scan brackets and talons, no tile).</summary>
    public const string MarkKey = "BrandMark";

    /// <summary>Resource key of the horizontal logo with name and tagline.</summary>
    public const string LogoKey = "BrandLogo";

    private static readonly Lazy<BitmapImage> MarkOnDark = new(() => Load("mark-on-dark.png"));
    private static readonly Lazy<BitmapImage> MarkOnLight = new(() => Load("mark-on-light.png"));
    private static readonly Lazy<BitmapImage> LogoOnDark = new(() => Load("logo-on-dark.png"));
    private static readonly Lazy<BitmapImage> LogoOnLight = new(() => Load("logo-on-light.png"));

    /// <summary>Sets the resources to the variants made for <paramref name="theme"/>.</summary>
    public static void Apply(ApplicationTheme theme)
    {
        var resources = System.Windows.Application.Current?.Resources;
        if (resources is null) return;

        var dark = theme is ApplicationTheme.Dark or ApplicationTheme.HighContrast;
        resources[MarkKey] = (dark ? MarkOnDark : MarkOnLight).Value;
        resources[LogoKey] = (dark ? LogoOnDark : LogoOnLight).Value;
    }

    private static BitmapImage Load(string name)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri($"pack://application:,,,/Assets/{name}");
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
