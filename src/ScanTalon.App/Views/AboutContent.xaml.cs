using System.Reflection;
using System.Windows.Controls;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;

namespace ScanTalon.App.Views;

/// <summary>The body of the About dialog: logo, version and a short description.</summary>
public partial class AboutContent : UserControl
{
    /// <summary>Creates the view and fills in the version of the running app.</summary>
    public AboutContent()
    {
        InitializeComponent();
        VersionText.Text = Text.Format(Strings.About_Version, AppVersion());
    }

    /// <summary>
    /// The product version from Directory.Build.props, e.g. "0.2.0". The SDK appends the commit
    /// ("0.2.0+a8ab69c") to the informational version, which says nothing to a user, so that part is cut off.
    /// </summary>
    private static string AppVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? assembly.GetName().Version?.ToString(3)
                      ?? "";
        var plus = version.IndexOf('+');
        return plus < 0 ? version : version[..plus];
    }
}
