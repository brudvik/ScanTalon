using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.App.ViewModels;

// Cleaning up pages: white paper for grey or yellowed sheets, pure black and white for text, and
// filling the holes of a hole punch.
public sealed partial class MainViewModel
{
    /// <summary>Makes the paper of the selected pages white and the ink dark, keeping colours.</summary>
    [RelayCommand(CanExecute = nameof(CanClean))]
    private Task WhitenPaperAsync() => CleanAsync(CleanupMode.WhitenPaper);

    /// <summary>Turns the selected pages into pure black and white.</summary>
    [RelayCommand(CanExecute = nameof(CanClean))]
    private Task BlackAndWhiteAsync() => CleanAsync(CleanupMode.BlackAndWhite);

    private bool CanClean() => SelectedPageIds.Count > 0 && !IsBusy;

    /// <summary>Fills punched filing holes along the edges of the selected pages and says how many were found.</summary>
    [RelayCommand(CanExecute = nameof(CanClean))]
    private Task RemovePunchHolesAsync() => RunAsync(() => Strings.Busy_RemovingHoles, async ct =>
    {
        var holes = await _mediator.Send(new RemovePunchHolesCommand(SelectedPageIds), ct);
        if (holes == 0) ShowInfo(() => Strings.Msg_NoHoles_Title, () => Strings.Msg_NoHoles);
        else ShowUndoable(() => Strings.Msg_HolesRemoved_Title, () => Text.Plural(holes, null, Strings.Msg_HolesRemoved_One, Strings.Msg_HolesRemoved_Many));
    });

    /// <summary>Selects every page, so the page commands work on the whole document (Ctrl+A in the list does the same).</summary>
    [RelayCommand(CanExecute = nameof(HasPages))]
    private void SelectAllPages() => SelectAllRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Raised by <see cref="SelectAllPagesCommand"/>; the page list selects every page, which updates the view models.</summary>
    public event EventHandler? SelectAllRequested;

    /// <summary>Cleans the selected pages and says how many; undo brings the originals back.</summary>
    private Task CleanAsync(CleanupMode mode) => RunAsync(() => Strings.Busy_Cleaning, async ct =>
    {
        var count = await _mediator.Send(new CleanPagesCommand(mode, SelectedPageIds), ct);
        ShowUndoable(() => Strings.Msg_Cleaned_Title, () => Text.Plural(count, null, Strings.Msg_Cleaned_One, Strings.Msg_Cleaned_Many));
    });
}
