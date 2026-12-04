using System.Windows.Controls;

namespace ScanTalon.App.Views;

/// <summary>
/// The center of the main window: empty state, preview with area marking, or the selected page,
/// with the scan progress on top. Pure markup bound to <see cref="ViewModels.MainViewModel"/>.
/// </summary>
public partial class DocumentView : UserControl
{
    /// <summary>Creates the view.</summary>
    public DocumentView()
    {
        InitializeComponent();
    }
}
