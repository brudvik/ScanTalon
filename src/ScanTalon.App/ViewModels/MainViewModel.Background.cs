using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// Running in the background: closing the window keeps ScanTalon in the notification area, so Ctrl+Alt+S
// and the scanner's panel keep working, and it can start with Windows without opening the window.
public sealed partial class MainViewModel
{
    /// <summary>Closing the window keeps ScanTalon running in the notification area.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartWithWindows))]
    public partial bool KeepRunning { get; set; }

    /// <summary>Start ScanTalon in the background when signing in to Windows; read from (and written to) Windows itself.</summary>
    [ObservableProperty]
    public partial bool StartsWithWindows { get; set; }

    /// <summary>Starting with Windows only makes sense when ScanTalon stays in the background.</summary>
    public bool CanStartWithWindows => KeepRunning;

    /// <summary>Raised when <see cref="KeepRunning"/> changes, so the window can show or hide its notification icon.</summary>
    public event EventHandler? KeepRunningChanged;

    /// <summary>Raised when something needs the user while the window may be hidden (a question at start-up).</summary>
    public event EventHandler? WindowWanted;

    partial void OnKeepRunningChanged(bool value)
    {
        _settings.KeepRunning = value;
        if (!value) StartsWithWindows = false;
        KeepRunningChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnStartsWithWindowsChanged(bool value)
    {
        try
        {
            if (StartWithWindows.IsOn != value) StartWithWindows.IsOn = value;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            // A policy may lock the Run key; say so rather than pretending it is on.
            _logger.LogWarning(ex, "Could not change starting with Windows");
            ShowWarning(() => Strings.Msg_StartWithWindows_Title, () => Strings.Msg_StartWithWindows);
        }
    }

    /// <summary>Reads both options at start-up (the start with Windows from the registry, which the user may have changed in Settings).</summary>
    private void LoadBackgroundOptions()
    {
        KeepRunning = _settings.KeepRunning;
        StartsWithWindows = KeepRunning && StartWithWindows.IsOn;
    }
}
