using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;

namespace ScanTalon.App.Views;

/// <summary>
/// The body of the About dialog: logo, version, a short description, the author with contact and
/// GitHub links, and the licence. The values come from <see cref="AppInfo"/>, so they follow
/// Directory.Build.props without being repeated here.
/// </summary>
public partial class AboutContent : UserControl
{
    /// <summary>Creates the view and fills in the version, the author and the links.</summary>
    public AboutContent()
    {
        InitializeComponent();
        VersionText.Text = Text.Format(Strings.About_Version, AppInfo.Version);
        AuthorText.Text = AppInfo.Author;
        Link(ContactLink, ContactText, "mailto:" + AppInfo.Contact);
        Link(ProfileLink, ProfileText, AppInfo.AuthorProfile);
        Link(RepositoryLink, RepositoryText, AppInfo.Repository);
        LicenseLink.NavigateUri = new Uri(AppInfo.LicenseUrl);
        ThirdPartyLink.NavigateUri = new Uri(AppInfo.ThirdPartyUrl);
    }

    /// <summary>Points a link at an address and shows the address in a readable form.</summary>
    private static void Link(System.Windows.Documents.Hyperlink link, System.Windows.Documents.Run text, string address)
    {
        link.NavigateUri = new Uri(address);
        text.Text = AppInfo.Display(address);
    }

    /// <summary>Opens the link in the browser or the mail program; a dialog cannot navigate by itself.</summary>
    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // No browser or mail program is set up: the address is still shown, so it can be typed.
        }
        e.Handled = true;
    }
}
