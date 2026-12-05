using System.Reflection;

namespace ScanTalon.App.Services;

/// <summary>
/// The app's version, author and links, read from the assembly. They are set once in
/// Directory.Build.props (<c>Version</c>, <c>Authors</c>, <c>RepositoryUrl</c> and the <c>AssemblyMetadata</c>
/// items), so a release only changes them there and the About dialog and the local API follow.
/// </summary>
public static class AppInfo
{
    private static readonly Assembly App = typeof(AppInfo).Assembly;

    /// <summary>
    /// The product version, e.g. "0.4.0". The SDK appends the commit ("0.4.0+a8ab69c") to the
    /// informational version, which says nothing to a user, so that part is cut off.
    /// </summary>
    public static string Version { get; } = ReadVersion();

    /// <summary>"ScanTalon 0.4.0", for the window's title bar.</summary>
    public static string TitleWithVersion => "ScanTalon " + Version;

    /// <summary>Who made ScanTalon.</summary>
    public static string Author { get; } = Metadata("Author");

    /// <summary>The author's e-mail address, for questions and bug reports.</summary>
    public static string Contact { get; } = Metadata("Contact");

    /// <summary>The author's GitHub profile.</summary>
    public static string AuthorProfile { get; } = Metadata("AuthorProfile");

    /// <summary>The source code on GitHub.</summary>
    public static string Repository { get; } = Metadata("Repository");

    /// <summary>The licence terms (MIT) in the repository.</summary>
    public static string LicenseUrl => Repository + "/blob/main/LICENSE";

    /// <summary>The licences of the components ScanTalon includes.</summary>
    public static string ThirdPartyUrl => Repository + "/blob/main/THIRD-PARTY-NOTICES.txt";

    /// <summary>The releases page, where new versions are published.</summary>
    public static string ReleasesUrl => Repository + "/releases";

    /// <summary>A web or mail address as shown to people: without "https://" or "mailto:".</summary>
    /// <param name="address">The address.</param>
    public static string Display(string address) =>
        address.Replace("https://", "", StringComparison.OrdinalIgnoreCase).Replace("mailto:", "", StringComparison.OrdinalIgnoreCase);

    private static string ReadVersion()
    {
        var version = App.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? App.GetName().Version?.ToString(3)
                      ?? "";
        var plus = version.IndexOf('+');
        return plus < 0 ? version : version[..plus];
    }

    private static string Metadata(string key) =>
        App.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value ?? "";
}
