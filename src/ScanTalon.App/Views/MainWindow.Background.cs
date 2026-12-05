using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;

namespace ScanTalon.App.Views;

// Running in the background: the notification icon, hiding instead of closing, starting hidden with
// Windows, and quitting for real.
public partial class MainWindow
{
    /// <summary>The icon by the clock; made the first time it is needed.</summary>
    private TrayIcon? _tray;

    /// <summary>The user chose Quit (or Windows is signing out): close for real, also when ScanTalon keeps running.</summary>
    private bool _quitting;

    /// <summary>The start-up work (contacting the scanner, the shortcut) has begun; it runs once, shown or hidden.</summary>
    private bool _started;

    /// <summary>Said once per session that ScanTalon is still running after the window was closed.</summary>
    private bool _toldStillRunning;

    /// <summary>Hooks up the background options; called from the constructor.</summary>
    private void InitializeBackground()
    {
        ContentRendered += async (_, _) => await StartAsync();
        _viewModel.KeepRunningChanged += (_, _) => UpdateTray();
        _viewModel.WindowWanted += (_, _) => ShowFromTray();
        _viewModel.RestartForUpdateRequested += async (_, _) => await RestartForUpdateAsync();
        System.Windows.Application.Current.SessionEnding += (_, _) => _quitting = true;
        UpdateTray();
    }

    /// <summary>Starts without showing the window (signing in to Windows): the shortcut and the scanner's panel work at once.</summary>
    public void StartHidden()
    {
        // The window needs its handle for the shortcut, though it is not shown.
        new WindowInteropHelper(this).EnsureHandle();
        _tray ??= CreateTray();
        _tray.Show();
        _ = StartAsync();
    }

    /// <summary>Shows the window (from the icon, a notification, or a second start of ScanTalon) and brings it forward.</summary>
    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Closes the window and ends ScanTalon, also when it would otherwise keep running.</summary>
    public void Quit()
    {
        _quitting = true;
        if (!IsVisible) ShowFromTray(); // the question about unsaved pages needs the window
        Close();
    }

    /// <summary>
    /// "Restart now" after a new version was downloaded: asks first when pages are not saved, then lets
    /// Velopack put the new version in place once ScanTalon has closed, and closes it for real (also when
    /// it would otherwise keep running by the clock). Velopack starts the new version.
    /// </summary>
    private async Task RestartForUpdateAsync()
    {
        if (!IsVisible) ShowFromTray();
        if (_viewModel.HasUnsavedPages &&
            !await _dialogs.ConfirmAsync(Strings.Confirm_Exit_Title, Localization.Text.Format(Strings.Confirm_Exit, _viewModel.PagesHeader), Strings.Confirm_ExitButton))
            return;
        _closeConfirmed = true;
        _viewModel.ApplyUpdateAfterExit();
        Quit();
    }

    /// <summary>The work at start-up, once: the shortcut, then the scanner and the rest (see <see cref="ViewModels.MainViewModel.InitializeAsync"/>).</summary>
    private async Task StartAsync()
    {
        if (_started) return;
        _started = true;
        UpdateShortcut();
        await _viewModel.InitializeAsync();
    }

    /// <summary>
    /// With "keep running" on, closing only hides the window. Returns true when it did, so the close is
    /// cancelled; the pages stay, and so does the shortcut and the entry on the scanner's panel.
    /// </summary>
    private bool HideInsteadOfClosing(CancelEventArgs e)
    {
        if (_quitting || !_viewModel.KeepRunning) return false;
        e.Cancel = true;
        Hide();
        if (!_toldStillRunning)
        {
            _toldStillRunning = true;
            _toasts.Show(Strings.Tray_StillRunning_Title, Strings.Tray_StillRunning, null, Strings.Info_OpenPdf, Strings.Info_ShowInFolder);
        }
        return true;
    }

    /// <summary>Shows the icon while ScanTalon may keep running, and takes it away when not.</summary>
    private void UpdateTray()
    {
        if (_viewModel.KeepRunning)
        {
            _tray ??= CreateTray();
            _tray.Show();
        }
        else _tray?.Hide();
    }

    private TrayIcon CreateTray()
    {
        var tray = new TrayIcon(ShowFromTray, OpenTrayMenu) { ToolTip = "ScanTalon" };
        Closed += (_, _) => tray.Dispose();
        return tray;
    }

    /// <summary>The icon's menu: open, scan to folder, quit.</summary>
    private void OpenTrayMenu()
    {
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        menu.Items.Add(Item(Strings.Tray_Open, ShowFromTray));
        menu.Items.Add(Item(Strings.Tray_ScanToFolder, async () => await _viewModel.ScanToFolderFromShortcutAsync()));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Strings.Tray_Quit, Quit));
        // The menu closes on a click elsewhere only when its owner is the foreground window.
        _tray!.BringForward();
        menu.IsOpen = true;

        static MenuItem Item(string header, Action run)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => run();
            return item;
        }
    }
}
