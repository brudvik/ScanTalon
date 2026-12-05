using System.Windows.Controls;

namespace ScanTalon.App.Views;

/// <summary>The status bar at the bottom of the window; everything in it is bound to the view model.</summary>
public partial class AppStatusBar : UserControl
{
    /// <summary>Creates the status bar.</summary>
    public AppStatusBar()
    {
        InitializeComponent();
    }
}
