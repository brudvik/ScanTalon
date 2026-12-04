using System.ComponentModel;
using System.Windows;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.App.ViewModels;
using Wpf.Ui.Controls;

namespace ScanTalon.App.Views;

/// <summary>
/// The main window: applies the theme, restores and remembers its size and position, and asks
/// before closing with unsaved pages. Everything else is in the view model and the three panels.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly IDialogService _dialogs;
    private readonly ThemeService _themes;

    /// <summary>Set once the user agreed to close with unsaved pages, so the second close goes through.</summary>
    private bool _closeConfirmed;

    /// <summary>Creates the window for <paramref name="viewModel"/>; the scanner is contacted once it is loaded.</summary>
    public MainWindow(MainViewModel viewModel, IDialogService dialogs, ThemeService themes)
    {
        _viewModel = viewModel;
        _dialogs = dialogs;
        _themes = themes;
        DataContext = viewModel;

        InitializeComponent();
        themes.Apply(viewModel.Appearance.SelectedTheme.Value, this);

        RestorePlacement(viewModel.WindowPlacement);
        Loaded += async (_, _) => await _viewModel.InitializeAsync();
    }

    /// <summary>Remembers the window placement and settings; asks first when pages are not saved.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        // RestoreBounds is the normal-state size also while maximized, so un-maximizing next time looks right.
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        _viewModel.WindowPlacement = new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, WindowState == WindowState.Maximized);
        _viewModel.SaveSettings();
        if (_closeConfirmed || !_viewModel.HasUnsavedPages) return;

        // The dialog is asynchronous, so cancel this close and close again if the user agrees.
        e.Cancel = true;
        var message = Text.Format(Strings.Confirm_Exit, _viewModel.PagesHeader);
        if (await _dialogs.ConfirmAsync(Strings.Confirm_Exit_Title, message, Strings.Confirm_ExitButton))
        {
            _closeConfirmed = true;
            Close();
        }
        else
        {
            _themes.ResumeAfterCancelledClose();
        }
    }

    /// <summary>Puts the window back where it was, unless that place is no longer on any screen.</summary>
    private void RestorePlacement(WindowPlacement? placement)
    {
        if (placement is null || placement.Width < MinWidth || placement.Height < MinHeight) return;

        // Only if the title bar would be on a screen that still exists (a monitor may have been unplugged).
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!screen.IntersectsWith(new Rect(placement.Left, placement.Top, placement.Width, 40))) return;

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = placement.Left;
        Top = placement.Top;
        Width = placement.Width;
        Height = placement.Height;
        if (placement.Maximized) WindowState = WindowState.Maximized;
    }
}
