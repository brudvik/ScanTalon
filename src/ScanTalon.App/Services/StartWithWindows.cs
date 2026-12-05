using Microsoft.Win32;

namespace ScanTalon.App.Services;

/// <summary>
/// Starts ScanTalon in the background when the user signs in to Windows, so Ctrl+Alt+S and the scanner's
/// panel work from the start of the day, without opening the window.
/// </summary>
/// <remarks>
/// Uses the user's own Run key (no administrator needed), which Windows also lists under Settings →
/// Apps → Startup, where the user can turn it off too. The program is started with
/// <see cref="BackgroundArgument"/>, which keeps the window hidden.
/// </remarks>
internal static class StartWithWindows
{
    /// <summary>The command-line argument for a start without a window.</summary>
    public const string BackgroundArgument = "--background";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ScanTalon";

    /// <summary>Whether ScanTalon starts when the user signs in.</summary>
    public static bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value && Environment.ProcessPath is { } exe) key.SetValue(ValueName, $"\"{exe}\" {BackgroundArgument}");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
