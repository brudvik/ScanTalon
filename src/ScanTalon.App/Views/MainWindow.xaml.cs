using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ScanTalon.App.Services;
using ScanTalon.App.ViewModels;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace ScanTalon.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly IDialogService _dialogs;
    private Point? _dragStart;
    private bool _closeConfirmed;

    public MainWindow(MainViewModel viewModel, IDialogService dialogs)
    {
        _viewModel = viewModel;
        _dialogs = dialogs;
        DataContext = viewModel;

        // Follow the Windows light/dark setting.
        ApplicationThemeManager.ApplySystemTheme();
        InitializeComponent();
        var useSystemAccent = !IsGreyish(SystemParameters.WindowGlassColor);
        SystemThemeWatcher.Watch(this, WindowBackdropType.Mica, updateAccents: useSystemAccent);
        if (!useSystemAccent)
        {
            // A grey Windows accent makes the main buttons look disabled; use Windows' default blue instead.
            ApplicationAccentColorManager.Apply(Color.FromRgb(0x00, 0x67, 0xC0), ApplicationThemeManager.GetAppTheme());
        }

        Loaded += async (_, _) => await _viewModel.InitializeAsync();
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _viewModel.SaveSettings();
        if (_closeConfirmed || !_viewModel.HasUnsavedPages) return;

        // Ask asynchronously, then close again if the user agrees.
        e.Cancel = true;
        if (await _dialogs.ConfirmAsync("Avslutte?", $"Dokumentet har {_viewModel.PagesHeader} som ikke er lagret som PDF.", "Avslutt uten å lagre"))
        {
            _closeConfirmed = true;
            Close();
        }
    }

    // ── Drag and drop to reorder pages ─────────────────────────────────────

    private void PageList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        _dragStart = e.GetPosition(PageList);

    private void PageList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed) return;

        var delta = start - e.GetPosition(PageList);
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _dragStart = null;
        if (ItemAt(e.OriginalSource) is { } page)
            DragDrop.DoDragDrop(PageList, new DataObject(typeof(PageViewModel), page), DragDropEffects.Move);
    }

    private async void PageList_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(PageViewModel)) is not PageViewModel page) return;

        var target = ItemAt(e.OriginalSource);
        var index = target is null ? _viewModel.Pages.Count - 1 : _viewModel.Pages.IndexOf(target);
        if (index < 0 || target == page) return;

        await _viewModel.MovePageAsync(page, index);
        _viewModel.SelectedPage = page;
    }

    private static bool IsGreyish(Color color)
    {
        var max = Math.Max(color.R, Math.Max(color.G, color.B));
        var min = Math.Min(color.R, Math.Min(color.G, color.B));
        return max == 0 || (max - min) / (double)max < 0.25;
    }

    private static PageViewModel? ItemAt(object source)
    {
        var element = source as DependencyObject;
        while (element is not null and not ListBoxItem)
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        return (element as ListBoxItem)?.DataContext as PageViewModel;
    }
}
