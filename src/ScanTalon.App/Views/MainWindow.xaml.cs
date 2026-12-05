using System.ComponentModel;
using System.Windows;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.App.ViewModels;
using Wpf.Ui.Controls;

namespace ScanTalon.App.Views;

/// <summary>
/// The main window: applies the theme, opens centered with the size it had last time, and asks
/// before closing with unsaved pages. Everything else is in the view model and the three panels;
/// running in the background is in <c>MainWindow.Background.cs</c>.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly IDialogService _dialogs;
    private readonly ThemeService _themes;
    private readonly Toasts _toasts;

    /// <summary>Ctrl+Alt+S from any program, when the user turned it on.</summary>
    private readonly GlobalShortcut _shortcut;

    /// <summary>Set once the user agreed to close with unsaved pages, so the second close goes through.</summary>
    private bool _closeConfirmed;

    /// <summary>Creates the window for <paramref name="viewModel"/>; the scanner is contacted once it is loaded.</summary>
    public MainWindow(MainViewModel viewModel, IDialogService dialogs, ThemeService themes, Toasts toasts)
    {
        _viewModel = viewModel;
        _dialogs = dialogs;
        _themes = themes;
        _toasts = toasts;
        toasts.Activated += OnToastActivated;
        viewModel.HandsFreeScanFinished += (_, _) => ReportHandsFreeScan();
        viewModel.SaveActionsGivenUp += (_, _) => ReportInBackground();
        DataContext = viewModel;

        InitializeComponent();
        themes.Apply(viewModel.Appearance.SelectedTheme.Value, this);

        RestoreSize(viewModel.WindowPlacement);
        _shortcut = new GlobalShortcut(OnShortcutPressed);
        viewModel.GlobalShortcutChanged += (_, _) => UpdateShortcut();
        // Start-up work after the first frame is on screen, not on Loaded: the window is still hidden then,
        // and the "restore unsaved pages" question would appear on its own, with no app behind it.
        InitializeBackground();
        Closed += (_, _) =>
        {
            _shortcut.Dispose();
            // Off the scanner's panel, so it does not list a computer that is gone. Off the UI thread, as
            // the window is closing; a scanner that does not answer drops the entry when it expires.
            Task.Run(_viewModel.WithdrawPanelOfferAsync).Wait(TimeSpan.FromSeconds(4));
            _viewModel.StopWatching();
        };
    }

    /// <summary>Takes or gives back Ctrl+Alt+S as the option says; reports when another program has it.</summary>
    private void UpdateShortcut()
    {
        if (!_viewModel.UseGlobalShortcut) _shortcut.Unregister();
        else if (!_shortcut.Register(this)) _viewModel.OnGlobalShortcutTaken();
    }

    /// <summary>Scans to the folder; <see cref="ReportHandsFreeScan"/> tells the user when it is done.</summary>
    private async void OnShortcutPressed() => await _viewModel.ScanToFolderFromShortcutAsync();

    /// <summary>
    /// A scan started from Ctrl+Alt+S or the scanner's panel is done. When the user is working in another
    /// program, the message bar is out of sight: say it with a Windows notification and a flashing taskbar button.
    /// </summary>
    private void ReportHandsFreeScan()
    {
        if (IsActive) return;
        GlobalShortcut.DrawAttention(this);
        _toasts.Show(_viewModel.InfoTitle, _viewModel.InfoMessage, _viewModel.HasLastSavedFile ? _viewModel.LastSavedFile : null,
            Strings.Info_OpenPdf, Strings.Info_ShowInFolder);
    }

    /// <summary>Something the user should know happened while the window was out of sight: say it with a Windows notification.</summary>
    private void ReportInBackground()
    {
        if (IsActive) return;
        _toasts.Show(_viewModel.InfoTitle, _viewModel.InfoMessage, null, Strings.Info_OpenPdf, Strings.Info_ShowInFolder);
    }

    /// <summary>A notification was clicked: open the file, show it in Explorer, or bring the window forward.</summary>
    private void OnToastActivated(ToastAction action, string? file)
    {
        if (file is not null && System.IO.File.Exists(file) && action != ToastAction.Show)
        {
            if (action == ToastAction.Open) _dialogs.Open(file);
            else _dialogs.ShowInFolder(file);
            return;
        }
        ShowFromTray();
    }

    /// <summary>Shows the copy cursor when files are dragged over the window, so it is clear they can be dropped.</summary>
    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; // pages dragged within the list handle themselves
        e.Effects = _viewModel.IsBusy ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    /// <summary>Adds the pages of dropped pictures and PDFs to the end of the document.</summary>
    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (_viewModel.IsBusy || e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
        e.Handled = true;
        await _viewModel.ImportFilesAsync(files);
    }

    /// <summary>Remembers the window placement and settings; asks first when pages are not saved.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        // RestoreBounds is the normal-state size also while maximized, so un-maximizing next time looks right.
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        _viewModel.WindowPlacement = new WindowPlacement(bounds.Width, bounds.Height, WindowState == WindowState.Maximized);
        _viewModel.SaveSettings();
        if (HideInsteadOfClosing(e) || _closeConfirmed || !_viewModel.HasUnsavedPages) return;

        // The dialog is asynchronous, so cancel this close and close again if the user agrees.
        e.Cancel = true;
        var message = Text.Format(Strings.Confirm_Exit, _viewModel.PagesHeader);
        if (await _dialogs.ConfirmAsync(Strings.Confirm_Exit_Title, message, Strings.Confirm_ExitButton))
        {
            _closeConfirmed = true;
            // The message box may run its own loop inside this Closing event, and a Close() made while
            // the window is still closing is ignored: close again once this event is over.
            await Dispatcher.InvokeAsync(Close, System.Windows.Threading.DispatcherPriority.Background);
        }
        else
        {
            _themes.ResumeAfterCancelledClose();
        }
    }

    /// <summary>
    /// Gives the window the size it had last time (shrunk to fit if the screen has become smaller) and
    /// maximizes it if it was maximized. The position is not restored: the window starts centered
    /// (WindowStartupLocation in the XAML), which is predictable and never lands on an unplugged monitor.
    /// </summary>
    private void RestoreSize(WindowPlacement? placement)
    {
        if (placement is null || placement.Width < MinWidth || placement.Height < MinHeight) return;

        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(placement.Width, workArea.Width);
        Height = Math.Min(placement.Height, workArea.Height);
        if (placement.Maximized) WindowState = WindowState.Maximized;
    }
}
