using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ScanTalon.App.ViewModels;

namespace ScanTalon.App.Views;

/// <summary>
/// The right column of the main window: the page list.
/// </summary>
/// <remarks>
/// The code-behind only handles input that has no command binding in WPF: dragging a page to a new
/// place, and Ctrl+Up/Down, which the list box would otherwise use to move keyboard focus. The actual
/// moving is done by the view model.
/// </remarks>
public partial class PagesPanel : UserControl
{
    /// <summary>Where the left mouse button went down, until the mouse has moved far enough to count as a drag.</summary>
    private Point? _dragStart;

    /// <summary>Creates the panel.</summary>
    public PagesPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old) old.SelectAllRequested -= SelectAll;
            if (e.NewValue is MainViewModel vm) vm.SelectAllRequested += SelectAll;
        };
    }

    /// <summary>Edit -> Select all pages: the list does it, so its own selection stays the one that counts.</summary>
    private void SelectAll(object? sender, EventArgs e) => PageList.SelectAll();

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <summary>Click, Ctrl/Shift-click or Ctrl+A changed which pages are selected: the commands follow.</summary>
    /// <remarks>
    /// The list's <see cref="ListBox.SelectedItems"/> is copied to the page view models here instead of
    /// binding each item's IsSelected: the list only makes items for the pages in view, so a binding
    /// would miss pages selected by Shift-click or Ctrl+A further down.
    /// </remarks>
    private void PageList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        var selected = PageList.SelectedItems.Cast<PageViewModel>().ToHashSet();
        foreach (var page in vm.Pages) page.IsSelected = selected.Contains(page);
        vm.OnPageSelectionChanged();
    }

    /// <summary>Ctrl+Up/Down move the selected page.</summary>
    private void PageList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Preview, because the list itself uses the arrow keys (also with Ctrl) to move focus.
        if (Keyboard.Modifiers != ModifierKeys.Control || ViewModel is not { } vm) return;
        var command = e.Key switch
        {
            Key.Up => vm.MoveUpCommand,
            Key.Down => vm.MoveDownCommand,
            _ => null
        };
        if (command is null) return;
        if (command.CanExecute(null)) command.Execute(null);
        e.Handled = true;
    }

    private void PageList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        _dragStart = e.GetPosition(PageList);

    /// <summary>Starts dragging the page under the mouse once it moved past the system's drag threshold.</summary>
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

    /// <summary>Moves the dropped page to the place of the page it was dropped on (or to the end).</summary>
    private async void PageList_Drop(object sender, DragEventArgs e)
    {
        if (ViewModel is not { } vm || e.Data.GetData(typeof(PageViewModel)) is not PageViewModel page) return;

        var target = ItemAt(e.OriginalSource);
        var index = target is null ? vm.Pages.Count - 1 : vm.Pages.IndexOf(target);
        if (index < 0 || target == page) return;

        await vm.MovePageAsync(page, index);
        vm.SelectedPage = page;
    }

    /// <summary>The page whose list item contains <paramref name="source"/> (the element under the mouse).</summary>
    private static PageViewModel? ItemAt(object source)
    {
        var element = source as DependencyObject;
        while (element is not null and not ListBoxItem)
        {
            // Text runs are not visuals, so fall back to the logical tree for them.
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }
        return (element as ListBoxItem)?.DataContext as PageViewModel;
    }
}
