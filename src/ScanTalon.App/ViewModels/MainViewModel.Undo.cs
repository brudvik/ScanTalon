using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.Application.Documents.Commands;

namespace ScanTalon.App.ViewModels;

// Undo and redo of changes to the pages: deleting, turning, moving, straightening, cutting out
// photos, importing, scanning and starting a new document.
public sealed partial class MainViewModel
{
    /// <summary>There is a change to undo; refreshed with the document.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    public partial bool HasUndo { get; set; }

    /// <summary>There is an undone change to do again; refreshed with the document.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
    public partial bool HasRedo { get; set; }

    /// <summary>Puts the pages back as they were before the last change (Ctrl+Z).</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private Task UndoAsync() => _mediator.Send(new UndoCommand());

    /// <summary>Does the last undone change again (Ctrl+Y).</summary>
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private Task RedoAsync() => _mediator.Send(new RedoCommand());

    /// <summary>Not while something runs: a scan adding pages would mix with the restored ones.</summary>
    private bool CanUndo() => HasUndo && !IsBusy;

    private bool CanRedo() => HasRedo && !IsBusy;
}
