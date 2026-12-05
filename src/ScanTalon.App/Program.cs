using Microsoft.Win32;
using ScanTalon.App.Services;
using Velopack;

namespace ScanTalon.App;

/// <summary>
/// The entry point. Velopack, which installs and updates ScanTalon, must run before anything else: when
/// the installer, the updater or the uninstaller starts ScanTalon with one of its own arguments, it does
/// its work and ends the process here, before WPF or the single-instance check are touched.
/// </summary>
/// <remarks>
/// WPF would generate a <c>Main</c> from App.xaml; the project names this class as its
/// <c>StartupObject</c> instead, and starts the WPF application the same way the generated one does.
/// </remarks>
public static class Program
{
    /// <summary>Lets Velopack handle its own starts, then runs the app.</summary>
    /// <param name="args">The command line; Velopack's own arguments never reach the app.</param>
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            // The same id as the Start menu shortcut and the notifications, so Windows groups them as one app.
            .SetAppUserModelId(Toasts.AppId)
            .OnBeforeUninstallFastCallback(_ => RemoveFromWindows())
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    /// <summary>
    /// Before uninstalling: takes away what ScanTalon put into Windows outside its own folder, so nothing
    /// points at a program that is gone. The settings and the log in %LOCALAPPDATA%\ScanTalon stay, so a
    /// reinstall carries on where it left off.
    /// </summary>
    private static void RemoveFromWindows()
    {
        try
        {
            StartWithWindows.IsOn = false;
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\AppUserModelId\{Toasts.AppId}", throwOnMissingSubKey: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            // Uninstalling goes on regardless; a stale entry only names a program that no longer starts.
        }
    }
}
