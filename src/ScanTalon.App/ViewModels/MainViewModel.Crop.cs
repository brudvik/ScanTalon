using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

// Cropping the shown page: the user marks the part to keep on the page in the middle, then crops.
public sealed partial class MainViewModel
{
    /// <summary>True while the middle shows the page with the crop marker instead of the plain page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPage))]
    [NotifyCanExecuteChangedFor(nameof(StartCropCommand), nameof(ApplyCropCommand), nameof(CancelCropCommand), nameof(CancelCommand))]
    public partial bool IsCropping { get; set; }

    /// <summary>The part of the page to keep, as fractions (0–1) of the page as shown. Empty until marked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCropArea))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCropCommand))]
    public partial Rect CropMarking { get; set; } = Rect.Empty;

    /// <summary>True when a part to keep is marked.</summary>
    public bool HasCropArea => ToCropArea(CropMarking) is { IsValid: true };

    /// <summary>Shows the page with the crop marker, so the part to keep can be marked.</summary>
    [RelayCommand(CanExecute = nameof(CanStartCrop))]
    private void StartCrop()
    {
        CropMarking = Rect.Empty;
        ShowPreview = false;
        IsCropping = true;
    }

    /// <summary>One page at a time, and not while something else runs: the page could change under the marking.</summary>
    private bool CanStartCrop() => HasSelectedPage() && !HasSeveralSelected && !IsCropping && !IsBusy;

    /// <summary>Crops the page to the marked part (Enter) and shows the result.</summary>
    [RelayCommand(CanExecute = nameof(CanApplyCrop))]
    private Task ApplyCropAsync()
    {
        var page = SelectedPage!;
        var area = ToCropArea(CropMarking)!;
        IsCropping = false;
        return RunAsync(() => Strings.Busy_Crop, ct => _mediator.Send(new CropPageCommand(page.Id, area), ct));
    }

    private bool CanApplyCrop() => IsCropping && HasCropArea && !IsBusy;

    /// <summary>Leaves the crop marker without changing the page (Esc).</summary>
    [RelayCommand(CanExecute = nameof(IsCropping))]
    private void CancelCrop() => IsCropping = false;

    /// <summary>Another page, or none, takes the place of the one being marked: the marking no longer applies.</summary>
    private void EndCropForOtherPage()
    {
        if (IsCropping) IsCropping = false;
        StartCropCommand.NotifyCanExecuteChanged();
    }

    private static CropArea? ToCropArea(Rect marking) =>
        marking.IsEmpty ? null : new CropArea(marking.X, marking.Y, marking.Width, marking.Height);
}
