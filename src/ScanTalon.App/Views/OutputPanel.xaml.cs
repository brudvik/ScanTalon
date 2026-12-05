using System.Windows.Controls;

namespace ScanTalon.App.Views;

/// <summary>
/// The "Save" card of the left column: format, image quality and the size estimate.
/// Pure markup bound to <see cref="ViewModels.MainViewModel"/>; there is no code behind it.
/// </summary>
public partial class OutputPanel : UserControl
{
    /// <summary>Creates the panel.</summary>
    public OutputPanel()
    {
        InitializeComponent();
    }
}
