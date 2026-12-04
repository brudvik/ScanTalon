using System.Windows.Controls;

namespace ScanTalon.App.Views;

/// <summary>
/// The left column of the main window: scanner, scan settings, post-processing and scan buttons.
/// Pure markup bound to <see cref="ViewModels.MainViewModel"/>; there is no code behind it.
/// </summary>
public partial class ControlPanel : UserControl
{
    /// <summary>Creates the panel.</summary>
    public ControlPanel()
    {
        InitializeComponent();
    }
}
