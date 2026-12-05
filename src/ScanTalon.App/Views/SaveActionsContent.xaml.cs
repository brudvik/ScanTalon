using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ScanTalon.App.Localization;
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
    private readonly Func<SaveAction, Task<(string Text, string? Link)>> _test;

    /// <summary>Creates the view.</summary>
    /// <param name="actions">The actions now, with readable headers.</param>
    /// <param name="profileNames">The scan profiles, offered for the profile condition.</param>
    /// <param name="test">Runs an action with the last saved file and says what happened, with where the receiver put it when it said so.</param>
    public SaveActionsContent(IEnumerable<SaveAction> actions, IReadOnlyList<string> profileNames, Func<SaveAction, Task<(string Text, string? Link)>> test)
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
        row.TestLink = null;
        try
        {
            (row.TestResult, row.TestLink) = await _test(row.ToAction());
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    /// <summary>Opens where the receiver put the document in the last test.</summary>
    private void OpenLink_Click(object sender, RoutedEventArgs e)
    {
        if (Selected?.TestLink is { } link) Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
    }

    /// <summary>
    /// Writes the actions to a JSON file to use on another computer or share with others: without the
    /// passwords, signing secrets and header values, which each user fills in for themselves.
    /// </summary>
    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = Strings.Actions_ShareFilter, FileName = "ScanTalon actions.json", Title = Strings.Actions_Export };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(Actions.Select(a => a.WithoutSecrets()).ToList(), ShareOptions));
            Tell(Text.Format(Strings.Actions_Exported, _rows.Count, Path.GetFileName(dialog.FileName)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Tell(ex.Message);
        }
    }

    /// <summary>
    /// Adds the actions of a JSON file written by <see cref="Export_Click"/>; a name already used gets a number.
    /// </summary>
    /// <remarks>
    /// The file may come from someone else, and an action runs a program or sends every document somewhere,
    /// so each one comes in turned off and without any secret the file carries: the user reads it, fills in
    /// their own secrets and turns it on.
    /// </remarks>
    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = Strings.Actions_ShareFilter, Title = Strings.Actions_Import };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var imported = JsonSerializer.Deserialize<List<SaveAction>>(File.ReadAllText(dialog.FileName), ShareOptions) ?? [];
            SaveActionRow? last = null;
            foreach (var action in imported.Where(a => a is not null && !string.IsNullOrWhiteSpace(a.Name)))
            {
                var name = action.Name.Trim();
                for (var n = 2; _rows.Any(r => string.Equals(r.Name.Trim(), name, StringComparison.CurrentCultureIgnoreCase)); n++) name = $"{action.Name.Trim()} ({n})";
                last = new SaveActionRow(action.WithoutSecrets() with { Name = name, Enabled = false });
                _rows.Add(last);
            }
            if (last is not null) ActionList.SelectedItem = last;
            Tell(Text.Format(Strings.Actions_Imported, imported.Count));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Tell(Text.Format(Strings.Actions_ImportFailed, ex.Message));
        }
    }

    /// <summary>Says how an export or import went, under the buttons.</summary>
    private void Tell(string text)
    {
        ShareResult.Text = text;
        ShareResult.Visibility = Visibility.Visible;
    }

    /// <summary>Readable JSON with the kinds as words, so a shared file can be read and edited by hand.</summary>
    private static readonly JsonSerializerOptions ShareOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
}
