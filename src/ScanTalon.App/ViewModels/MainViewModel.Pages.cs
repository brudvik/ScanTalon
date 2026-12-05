using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Queries;

namespace ScanTalon.App.ViewModels;

// The page list on the right: mirroring the document, and the commands for one page.
public sealed partial class MainViewModel
{
    /// <summary>
    /// Counts every change to the document (scan, rotate, move, delete, straighten). Compared with
    /// <see cref="_savedChanges"/> it tells whether there is anything the PDF does not contain yet,
    /// including pages from a cancelled scan and edits made while a save was running.
    /// </summary>
    private int _changes;

    /// <summary>The value of <see cref="_changes"/> when the last saved PDF took its snapshot.</summary>
    private int _savedChanges;

    /// <summary>The pages of the document, in order, as shown in the list.</summary>
    public ObservableCollection<PageViewModel> Pages { get; } = [];

    /// <summary>The page selected in the list, shown large in the middle.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPage), nameof(PageStatusText))]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand), nameof(MoveDownCommand), nameof(StraightenPageCommand), nameof(CropPhotosCommand))]
    public partial PageViewModel? SelectedPage { get; set; }

    /// <summary>"No pages", "1 page", "3 pages".</summary>
    public string PagesHeader => Text.Pages(Pages.Count);

    /// <summary>True when the document has pages.</summary>
    public bool HasPages => Pages.Count > 0;

    /// <summary>"Page 3 of 5" in the status bar, or the page count ("5 pages") when no page is selected.</summary>
    public string PageStatusText => SelectedPage is null ? PagesHeader
        : HasSeveralSelected ? Text.Format(Strings.Status_SelectedOf, SelectedCount, Pages.Count)
        : Text.Format(Strings.Status_PageOf, SelectedPage.Number, Pages.Count);

    private bool HasSelectedPage() => SelectedPage is not null;

    /// <summary>
    /// The pages the page commands work on, in document order: every page selected in the list, or
    /// the page shown when the list has no selection of its own yet.
    /// </summary>
    public IReadOnlyList<Guid> SelectedPageIds
    {
        get
        {
            var selected = Pages.Where(p => p.IsSelected).Select(p => p.Id).ToList();
            return selected.Count > 0 || SelectedPage is null ? selected : [SelectedPage.Id];
        }
    }

    /// <summary>The number of selected pages, for the status bar and the "selected pages" commands.</summary>
    public int SelectedCount => SelectedPageIds.Count;

    /// <summary>True when more than one page is selected.</summary>
    public bool HasSeveralSelected => SelectedCount > 1;

    /// <summary>The list's selection changed (click, Ctrl/Shift-click, Ctrl+A): update the commands that use it.</summary>
    public void OnPageSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSeveralSelected));
        OnPropertyChanged(nameof(PageStatusText));
        RotateLeftCommand.NotifyCanExecuteChanged();
        RotateRightCommand.NotifyCanExecuteChanged();
        DeletePageCommand.NotifyCanExecuteChanged();
        WhitenPaperCommand.NotifyCanExecuteChanged();
        BlackAndWhiteCommand.NotifyCanExecuteChanged();
        SaveSelectedCommand.NotifyCanExecuteChanged();
        StartCropCommand.NotifyCanExecuteChanged();
        StartEraseCommand.NotifyCanExecuteChanged();
        RemovePunchHolesCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Pages can be edited while a scan runs (they arrive one by one), but not while an operation
    /// covers the view, such as saving: the user could not see what they change.
    /// </summary>
    private bool CanEditPage() => HasSelectedPage() && !IsBusyBlocking;

    /// <summary>Like <see cref="CanEditPage"/>, for the commands that work on every selected page.</summary>
    private bool CanEditSelected() => SelectedPageIds.Count > 0 && !IsBusyBlocking;

    /// <summary>Turns the selected pages a quarter turn counter-clockwise.</summary>
    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private Task RotateLeftAsync() => _mediator.Send(new RotatePagesCommand(SelectedPageIds, -90));

    /// <summary>Turns the selected pages a quarter turn clockwise.</summary>
    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private Task RotateRightAsync() => _mediator.Send(new RotatePagesCommand(SelectedPageIds, 90));

    /// <summary>Turns every page a quarter turn clockwise (for a stack fed in sideways).</summary>
    [RelayCommand(CanExecute = nameof(CanEditAllPages))]
    private Task RotateAllAsync() => _mediator.Send(new RotateAllPagesCommand(90));

    /// <summary>Straightens the selected page and reports by how much it was turned.</summary>
    [RelayCommand(CanExecute = nameof(CanStraighten))]
    private Task StraightenPageAsync() => RunAsync(() => Strings.Busy_Straighten, async ct =>
    {
        var result = await _mediator.Send(new StraightenPageCommand(SelectedPage!.Id), ct);
        if (result.Degrees == 0) ShowInfo(() => Strings.Msg_PageStraight_Title, () => Strings.Msg_PageStraight);
        else ShowUndoable(() => Strings.Msg_PageStraightened_Title, () => Text.Format(Strings.Msg_PageStraightened, Math.Abs(result.Degrees)));
    }, blocking: false);

    private bool CanStraighten() => HasSelectedPage() && !IsBusy;

    private bool CanEditAllPages() => HasPages && !IsBusyBlocking;

    /// <summary>Deletes the selected pages and selects the next page, so Delete can be pressed repeatedly.</summary>
    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task DeletePageAsync()
    {
        var ids = SelectedPageIds;
        var index = Pages.ToList().FindIndex(p => p.Id == ids[0]);
        await _mediator.Send(new DeletePagesCommand(ids));
        // The change notification refreshes the list only later (it is posted to the dispatcher), so
        // refresh now: otherwise the "neighbour" picked below would be the deleted page itself.
        await RefreshDocumentAsync();
        SelectedPage = Pages.Count == 0 ? null : Pages[Math.Min(index, Pages.Count - 1)];
        ShowUndoable(() => Strings.Msg_PagesDeleted_Title,
            () => Text.Plural(ids.Count, null, Strings.Msg_PagesDeleted_One, Strings.Msg_PagesDeleted_Many));
    }

    /// <summary>Moves the selected page one place up.</summary>
    [RelayCommand(CanExecute = nameof(CanEditPage))]
    private Task MoveUpAsync() => MoveSelected(-1);

    /// <summary>Moves the selected page one place down.</summary>
    [RelayCommand(CanExecute = nameof(CanEditPage))]
    private Task MoveDownAsync() => MoveSelected(+1);

    private Task MoveSelected(int delta)
    {
        var page = SelectedPage!;
        var target = Pages.IndexOf(page) + delta;
        return target < 0 || target >= Pages.Count
            ? Task.CompletedTask
            : _mediator.Send(new MovePageCommand(page.Id, target));
    }

    /// <summary>Moves a page to a new place; called by drag and drop in the page list.</summary>
    public Task MovePageAsync(PageViewModel page, int targetIndex) =>
        IsBusyBlocking ? Task.CompletedTask : _mediator.Send(new MovePageCommand(page.Id, targetIndex));

    partial void OnSelectedPageChanged(PageViewModel? value)
    {
        if (value is not null) ShowPreview = false;
        EndMarkingForOtherPage();
        OnPageSelectionChanged();
    }

    /// <summary>The document changed in the application layer (scan, rotate, delete, …): mirror it.</summary>
    public void Receive(DocumentChangedMessage message)
    {
        _changes++;
        ClearSearchHits();
        ScheduleReadAhead();
        _ = RefreshDocumentAsync();
    }

    /// <summary>
    /// Brings <see cref="Pages"/> in line with the document with as few changes as possible, so the
    /// list does not flicker and thumbnails are not decoded again.
    /// </summary>
    /// <remarks>
    /// Existing page view models are reused and moved; new pages get a new one; a page whose image
    /// was replaced (straightened, cleaned up) loads the new image into its view model. The newest
    /// added page is selected, so the user follows the scan as pages arrive.
    /// </remarks>
    private async Task RefreshDocumentAsync()
    {
        var document = await _mediator.Send(new GetDocumentQuery());
        var existing = Pages.ToDictionary(p => p.Id);
        PageViewModel? added = null;

        for (var i = 0; i < document.Pages.Count; i++)
        {
            var dto = document.Pages[i];
            // A new image (straightened, cleaned up, undone) is loaded into the same view model, so the selection stays.
            if (existing.TryGetValue(dto.Id, out var vm) && vm.ImagePath != dto.ImagePath) vm.ReplaceImage(dto.ImagePath);
            if (vm is null)
            {
                vm = new PageViewModel(dto.Id, dto.ImagePath);
                added = vm;
            }
            vm.Number = dto.Number;
            vm.Rotation = dto.Rotation;

            var current = Pages.IndexOf(vm);
            if (current == i) continue;
            if (current >= 0) Pages.Move(current, i);
            else Pages.Insert(i, vm);
        }
        while (Pages.Count > document.Pages.Count) Pages.RemoveAt(Pages.Count - 1);

        if (added is not null) SelectedPage = added;
        if (SelectedPage is not null && !Pages.Contains(SelectedPage)) SelectedPage = null;

        IsAwaitingBacks = document.IsAwaitingDuplexBacks;
        HasUndo = document.CanUndo;
        HasRedo = document.CanRedo;
        PendingFronts = document.PendingDuplexFronts;
        OnPropertyChanged(nameof(PagesHeader));
        OnPropertyChanged(nameof(HasPages));
        OnPropertyChanged(nameof(ShowPage));
        OnPageSelectionChanged(); // also the status text: the number changes when pages move
        SaveCommand.NotifyCanExecuteChanged();
        SaveAsCommand.NotifyCanExecuteChanged();
        AppendToPdfCommand.NotifyCanExecuteChanged();
        CropPhotosCommand.NotifyCanExecuteChanged();
        TurnPagesUprightCommand.NotifyCanExecuteChanged();
        _ = UpdateSizeEstimateAsync();
        RotateAllCommand.NotifyCanExecuteChanged();
        SelectAllPagesCommand.NotifyCanExecuteChanged();
        CopyTextCommand.NotifyCanExecuteChanged();
        SaveTextCommand.NotifyCanExecuteChanged();
        EmailCommand.NotifyCanExecuteChanged();
        PrintCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        OpenSearchCommand.NotifyCanExecuteChanged();
        if (!HasPages && IsSearchOpen) CloseSearch();
    }
}
