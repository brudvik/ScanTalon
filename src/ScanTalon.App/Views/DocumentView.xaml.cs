using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ScanTalon.App.ViewModels;

namespace ScanTalon.App.Views;

/// <summary>
/// The center of the main window: empty state, preview with area marking, or the selected page,
/// with the scan progress and the search bar on top. Markup bound to <see cref="MainViewModel"/>; the only
/// code puts the cursor in the search box when the search is opened.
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
    }

    /// <summary>Puts the cursor in the search box with its text selected, so typing replaces the last search.</summary>
    /// <remarks>After layout: the box only becomes visible (and focusable) once the bar has been shown.</remarks>
    private void FocusSearchBox(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }, DispatcherPriority.Input);
}
