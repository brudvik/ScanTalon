using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

/// <summary>What a marking on the page is for.</summary>
public enum MarkingTool
{
    /// <summary>Keep the marked part, cut the rest away; one marking, then back to the page.</summary>
    Crop,

    /// <summary>Wipe the marked part clean; marking after marking until "Done".</summary>
    Erase
}

// Marking a part of the shown page: to crop the page to it, or to erase it. The page is shown with the
// marker in the middle; Enter applies the marking, Esc leaves.
public sealed partial class MainViewModel
{
    /// <summary>True while the middle shows the page with the marker instead of the plain page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPage))]
    [NotifyCanExecuteChangedFor(nameof(StartCropCommand), nameof(StartEraseCommand), nameof(ApplyMarkingCommand),
        nameof(EndMarkingCommand), nameof(CancelCommand))]
    public partial bool IsMarking { get; set; }

    /// <summary>What the marking is for; decides the texts of the bar under the page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MarkingHint), nameof(MarkingApplyText), nameof(MarkingApplyTooltip), nameof(MarkingEndText),
        nameof(MarkingEndTooltip), nameof(IsErasing))]
    public partial MarkingTool Tool { get; set; }

    /// <summary>The marked part, as fractions (0–1) of the page as shown. Empty until marked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMarking))]
    [NotifyCanExecuteChangedFor(nameof(ApplyMarkingCommand))]
    public partial Rect Marking { get; set; } = Rect.Empty;

    /// <summary>True when a part large enough to work with is marked.</summary>
    public bool HasMarking => ToPageArea(Marking) is { IsValid: true };

    /// <summary>True while erasing, for the eraser icon on the apply button.</summary>
    public bool IsErasing => Tool == MarkingTool.Erase;

    /// <summary>The hint under the page: what to mark and what happens.</summary>
    public string MarkingHint => IsErasing ? Strings.Erase_Hint : Strings.Crop_Hint;

    /// <summary>"Crop" or "Erase".</summary>
    public string MarkingApplyText => IsErasing ? Strings.Erase_Apply : Strings.Crop_Apply;

    /// <summary>The apply button's tooltip.</summary>
    public string MarkingApplyTooltip => IsErasing ? Strings.Erase_Apply_Tooltip : Strings.Crop_Apply_Tooltip;

    /// <summary>"Cancel" for cropping (nothing happened yet), "Done" for erasing (each erase is already applied).</summary>
    public string MarkingEndText => IsErasing ? Strings.Erase_Done : Strings.Crop_Cancel;

    /// <summary>The end button's tooltip.</summary>
    public string MarkingEndTooltip => IsErasing ? Strings.Erase_Done_Tooltip : Strings.Crop_Cancel_Tooltip;

    /// <summary>Shows the page with the marker, to mark the part to keep.</summary>
    [RelayCommand(CanExecute = nameof(CanStartMarking))]
    private void StartCrop() => StartMarking(MarkingTool.Crop);

    /// <summary>Shows the page with the marker, to mark parts to wipe clean one after the other.</summary>
    [RelayCommand(CanExecute = nameof(CanStartMarking))]
    private void StartErase() => StartMarking(MarkingTool.Erase);

    private void StartMarking(MarkingTool tool)
    {
        Tool = tool;
        Marking = Rect.Empty;
        ShowPreview = false;
        IsMarking = true;
    }

    /// <summary>One page at a time, and not while something else runs: the page could change under the marking.</summary>
    private bool CanStartMarking() => HasSelectedPage() && !HasSeveralSelected && !IsMarking && !IsBusy;

    /// <summary>
    /// Applies the marking (Enter): crops the page and shows the result, or erases the part and stays,
    /// with the marking cleared, for the next one.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApplyMarking))]
    private Task ApplyMarkingAsync()
    {
        var page = SelectedPage!;
        var area = ToPageArea(Marking)!;
        if (Tool == MarkingTool.Crop)
        {
            IsMarking = false;
            return RunAsync(() => Strings.Busy_Crop, ct => _mediator.Send(new CropPageCommand(page.Id, area), ct));
        }
        Marking = Rect.Empty;
        return RunAsync(() => Strings.Busy_Erase, ct => _mediator.Send(new ErasePageCommand(page.Id, area), ct), blocking: false);
    }

    private bool CanApplyMarking() => IsMarking && HasMarking && !IsBusy;

    /// <summary>Leaves the marker (Esc): without changing the page when cropping, keeping what was erased when erasing.</summary>
    [RelayCommand(CanExecute = nameof(IsMarking))]
    private void EndMarking() => IsMarking = false;

    /// <summary>Another page, or none, takes the place of the one being marked: the marking no longer applies.</summary>
    private void EndMarkingForOtherPage()
    {
        if (IsMarking) IsMarking = false;
        StartCropCommand.NotifyCanExecuteChanged();
        StartEraseCommand.NotifyCanExecuteChanged();
    }

    private static PageArea? ToPageArea(Rect marking) =>
        marking.IsEmpty ? null : new PageArea(marking.X, marking.Y, marking.Width, marking.Height);
}
