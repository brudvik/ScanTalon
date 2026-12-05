using System.Windows;
using System.Windows.Controls;

namespace ScanTalon.App.Views;

/// <summary>
/// The menu bar. All items run view model commands, except File → Exit, which closes the window:
/// closing is the window's business, and its own close handling already asks about unsaved pages.
/// </summary>
public partial class AppMenu : UserControl
{
    /// <summary>Creates the menu bar.</summary>
    public AppMenu()
    {
        InitializeComponent();
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        // Exit ends ScanTalon, also when closing the window would only hide it.
        if (Window.GetWindow(this) is MainWindow main) main.Quit();
        else Window.GetWindow(this)?.Close();
    }
}
