using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Resources;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.Views;

/// <summary>One editable rule in the archive rules dialog.</summary>
public sealed partial class ArchiveRuleRow : ObservableObject
{
    /// <summary>What to look for in the document's kind and sender.</summary>
    [ObservableProperty]
    public partial string When { get; set; } = "";

    /// <summary>The folder, relative to the save folder or a full path.</summary>
    [ObservableProperty]
    public partial string Folder { get; set; } = "";

    /// <summary>Made by ScanTalon from where the user saved; becomes the user's own once edited.</summary>
    public bool Learned { get; set; }

    /// <summary>"Learned from where you saved", for rules ScanTalon made; null for the user's own.</summary>
    public string? LearnedHint => Learned ? Strings.Archive_Learned : null;

    partial void OnWhenChanged(string value) => Learned = false;

    partial void OnFolderChanged(string value) => Learned = false;
}

/// <summary>
/// The body of the archive rules dialog. It edits a copy of the rules; <see cref="Rules"/> gives the
/// result, without empty rows, when the user saves.
/// </summary>
public partial class ArchiveRulesContent : UserControl
{
    private readonly ObservableCollection<ArchiveRuleRow> _rows;

    /// <summary>Creates the view with a row per rule.</summary>
    /// <param name="rules">The rules now.</param>
    public ArchiveRulesContent(IEnumerable<ArchiveRule> rules)
    {
        InitializeComponent();
        _rows = new(rules.Select(r =>
        {
            var row = new ArchiveRuleRow { When = r.When, Folder = r.Folder };
            row.Learned = r.Learned; // after the text, which would clear it
            return row;
        }));
        RuleList.ItemsSource = _rows;
    }

    /// <summary>The rules as edited, the user's own first in their order, then the learned ones.</summary>
    public IReadOnlyList<ArchiveRule> Rules => _rows
        .Where(r => !string.IsNullOrWhiteSpace(r.When) && !string.IsNullOrWhiteSpace(r.Folder))
        .Select(r => new ArchiveRule(r.When.Trim(), r.Folder.Trim(), r.Learned))
        .OrderBy(r => r.Learned)
        .ToList();

    private void Add_Click(object sender, RoutedEventArgs e) => _rows.Add(new ArchiveRuleRow());

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ArchiveRuleRow row) _rows.Remove(row);
    }
}
