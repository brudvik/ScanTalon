using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Actions;

namespace ScanTalon.App.Views;

/// <summary>
/// The body of the "Sent documents" dialog: shows <see cref="SaveActionLog"/> and follows it while open,
/// so a document handed on from the queue or the scanner's panel appears without reopening.
/// </summary>
public partial class SaveActionLogContent : UserControl
{
    private readonly SaveActionLog _log;
    private readonly Func<SaveActionLogEntry, Task<string>> _runAgain;

    /// <summary>Creates the view.</summary>
    /// <param name="log">The log to show.</param>
    /// <param name="runAgain">Runs an entry's action again for its document, with the action as set up now; returns what happened.</param>
    public SaveActionLogContent(SaveActionLog log, Func<SaveActionLogEntry, Task<string>> runAgain)
    {
        _log = log;
        _runAgain = runAgain;
        InitializeComponent();
        Refresh();
        _log.Changed += OnLogChanged;
        Unloaded += (_, _) => _log.Changed -= OnLogChanged;
    }

    private SaveActionLogRow? Selected => Entries.SelectedItem as SaveActionLogRow;

    /// <summary>The log changed, perhaps on another thread: show it again on this one.</summary>
    private void OnLogChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        var selected = Selected?.Entry;
        var rows = _log.Entries.Select(e => new SaveActionLogRow(e)).ToList();
        Entries.ItemsSource = rows;
        Entries.SelectedItem = rows.FirstOrDefault(r => r.Entry == selected);
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Entries_SelectionChanged(this, null!);
    }

    private void Entries_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RunAgainButton.IsEnabled = Selected is { HasFile: true };
        OpenFileButton.IsEnabled = Selected is { HasFile: true };
        OpenLinkButton.IsEnabled = Selected is { HasLink: true };
    }

    private async void RunAgain_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        RunAgainButton.IsEnabled = false;
        Status.Text = Strings.Actions_Testing;
        try
        {
            Status.Text = await _runAgain(row.Entry);
        }
        finally
        {
            Entries_SelectionChanged(this, null!);
        }
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is { HasFile: true } row) Process.Start(new ProcessStartInfo(row.Entry.Document.Files[0]) { UseShellExecute = true });
    }

    private void OpenLink_Click(object sender, RoutedEventArgs e)
    {
        if (Selected?.Entry.Link is { } link) Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _log.Clear();
        Status.Text = "";
    }
}
