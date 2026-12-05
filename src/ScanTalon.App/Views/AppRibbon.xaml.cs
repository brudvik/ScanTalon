using System.Windows.Controls;

namespace ScanTalon.App.Views;

/// <summary>The ribbon under the menu bar; all buttons are bound to view model commands.</summary>
public partial class AppRibbon : UserControl
{
    /// <summary>Creates the ribbon.</summary>
    public AppRibbon()
    {
        InitializeComponent();
    }
}
