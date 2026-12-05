using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

// Splitting a scanned stack into several files at blank pages or separator sheets, and printing
// separator sheets.
public sealed partial class MainViewModel
{
    /// <summary>The ways a stack can be split when saved.</summary>
    public IReadOnlyList<Option<SplitMode>> SplitModes { get; } =
    [
        new(SplitMode.None, "Split_None"),
        new(SplitMode.BlankPages, "Split_BlankPages"),
        new(SplitMode.SeparatorSheets, "Split_SeparatorSheets")
    ];

    /// <summary>The chosen way of splitting.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSplittingAtSheets))]
    public partial Option<SplitMode>? SelectedSplitMode { get; set; }

    /// <summary>Shows the "Print separator sheet" button when splitting at separator sheets.</summary>
    public bool IsSplittingAtSheets => Split == SplitMode.SeparatorSheets;

    /// <summary>The way to split; not at all until the user picks one.</summary>
    private SplitMode Split => SelectedSplitMode?.Value ?? SplitMode.None;

    /// <summary>Reads the remembered choice; called once at start-up.</summary>
    private void LoadSplitSettings() =>
        SelectedSplitMode = SplitModes.FirstOrDefault(o => o.Value == _settings.Split) ?? SplitModes[0];

    partial void OnSelectedSplitModeChanged(Option<SplitMode>? value)
    {
        if (value is not null) _settings.Split = value.Value;
    }

    /// <summary>
    /// Writes a separator sheet as a PDF and opens it, so the user can print as many as they need and
    /// put one between the documents in the stack.
    /// </summary>
    [RelayCommand]
    private Task PrintSeparatorSheetAsync() => RunAsync(() => Strings.Busy_SavePdf, async ct =>
    {
        // A new name each time: a PDF viewer may still hold the previous sheet open and locked.
        var path = Path.Combine(Path.GetTempPath(), $"{Strings.Separator_FileName} {DateTime.Now:HHmmss}.pdf");
        await _mediator.Send(new WriteSeparatorSheetCommand(path, Strings.Separator_Title, Strings.Separator_Instructions), ct);
        _dialogs.Open(path);
    });
}
