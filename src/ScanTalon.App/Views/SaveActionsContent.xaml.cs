using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ScanTalon.App.Resources;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.Views;

/// <summary>
/// The body of the "After saving" dialog. It edits copies of the actions; <see cref="Actions"/> gives
/// the result when the user saves.
/// </summary>
public partial class SaveActionsContent : UserControl
{
    private readonly ObservableCollection<SaveActionRow> _rows;
    private readonly Func<SaveAction, Task<string>> _test;

    /// <summary>Creates the view.</summary>
    /// <param name="actions">The actions now, with readable headers.</param>
    /// <param name="profileNames">The scan profiles, offered for the profile condition.</param>
    /// <param name="test">Runs an action with the last saved file and says what happened.</param>
    public SaveActionsContent(IEnumerable<SaveAction> actions, IReadOnlyList<string> profileNames, Func<SaveAction, Task<string>> test)
    {
        ProfileNames = profileNames;
        _test = test;
        InitializeComponent();
        _rows = new(actions.Select(a => new SaveActionRow(a)));
        ActionList.ItemsSource = _rows;
        ActionList.SelectedItem = _rows.FirstOrDefault();
    }

    /// <summary>The scan profiles' names, for the profile box.</summary>
    public IReadOnlyList<string> ProfileNames { get; }

    /// <summary>The actions as edited, in their order.</summary>
    public IReadOnlyList<SaveAction> Actions => _rows.Select(r => r.ToAction()).ToList();

    private SaveActionRow? Selected => ActionList.SelectedItem as SaveActionRow;

    /// <summary>"Add" opens the list of templates under the button.</summary>
    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = AddButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (name, action) in SaveActionRow.Templates)
        {
            var item = new MenuItem { Header = name };
            item.Click += (_, _) =>
            {
                var row = new SaveActionRow(action);
                _rows.Add(row);
                ActionList.SelectedItem = row;
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        var index = _rows.IndexOf(row);
        _rows.Remove(row);
        ActionList.SelectedItem = _rows.Count == 0 ? null : _rows[Math.Min(index, _rows.Count - 1)];
    }

    /// <summary>Picks the program or script, or the folder, for the selected action.</summary>
    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        if (row.Kind == SaveActionKind.Command)
        {
            var dialog = new OpenFileDialog { Filter = Strings.Actions_ProgramFilter, Title = Strings.Actions_Program };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) row.Target = dialog.FileName;
        }
        else
        {
            var dialog = new OpenFolderDialog { Title = Strings.Actions_Folder };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) row.Target = dialog.FolderName;
        }
    }

    /// <summary>Runs the selected action as it stands with the last saved file, and shows what happened.</summary>
    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        var button = (Button)sender;
        button.IsEnabled = false;
        row.TestResult = Strings.Actions_Testing;
        try
        {
            row.TestResult = await _test(row.ToAction());
        }
        finally
        {
            button.IsEnabled = true;
        }
    }
}
