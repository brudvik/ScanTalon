using System.Windows.Controls;

namespace ScanTalon.App.Views;

/// <summary>
/// The "Save" card of the left column: format, quality, size estimate, file name and folder.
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
