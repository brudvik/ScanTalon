using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ScanTalon.App.Controls;
using ScanTalon.App.ViewModels;

namespace ScanTalon.App.Views;

/// <summary>
/// The center of the main window: empty state, preview with area marking, or the selected page,
/// with the scan progress and the search bar on top. Markup bound to <see cref="MainViewModel"/>; the code
/// puts the cursor in the search box when the search is opened, and zooms the page shown (Ctrl + plus,
/// Ctrl + minus, Ctrl+0), which is a matter of the view only.
/// </summary>
public partial class DocumentView : UserControl
{
    /// <summary>Creates the view.</summary>
    public DocumentView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) old.SearchFocusRequested -= FocusSearchBox;
            if (e.NewValue is MainViewModel model) model.SearchFocusRequested += FocusSearchBox;
        };
        Loaded += (_, _) =>
        {
            if (Window.GetWindow(this) is { } window) window.PreviewKeyDown += OnWindowKeyDown;
        };
    }

    /// <summary>The zoomable view on screen: the marker while marking, else the page.</summary>
    private ZoomBox? VisibleZoom => MarkingZoom.IsVisible ? MarkingZoom : PageZoom.IsVisible ? PageZoom : null;

    /// <summary>Ctrl + plus / minus zoom the page shown, Ctrl+0 fits it again; anywhere in the window, unless typing.</summary>
    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || VisibleZoom is not { } zoom || Keyboard.FocusedElement is TextBox) return;
        switch (e.Key)
        {
            case Key.OemPlus or Key.Add:
                zoom.ZoomIn();
                break;
            case Key.OemMinus or Key.Subtract:
                zoom.ZoomOut();
                break;
            case Key.D0 or Key.NumPad0:
                zoom.Fit();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => PageZoom.ZoomIn();

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => PageZoom.ZoomOut();

    private void ZoomFit_Click(object sender, RoutedEventArgs e) => PageZoom.Fit();

    /// <summary>Puts the cursor in the search box with its text selected, so typing replaces the last search.</summary>
    /// <remarks>After layout: the box only becomes visible (and focusable) once the bar has been shown.</remarks>
    private void FocusSearchBox(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }, DispatcherPriority.Input);
}
