using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Scanning.Commands;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.App.ViewModels;

// The preview of the glass and the area the user marks on it.
public sealed partial class MainViewModel
{
    /// <summary>The last preview of the glass; null before the first preview.</summary>
    [ObservableProperty]
    public partial BitmapSource? PreviewImage { get; set; }

    /// <summary>The part of the glass the preview image shows, in scanner units (1/300 inch).</summary>
    [ObservableProperty]
    public partial ScanRegion PreviewArea { get; set; }

    /// <summary>Marked area on the preview, as fractions (0–1) of the image. Empty when nothing is marked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectionSizeText))]
    public partial Rect Selection { get; set; } = Rect.Empty;

    /// <summary>True when an area is marked.</summary>
    public bool HasSelection => !Selection.IsEmpty;

    /// <summary>Size of the marked area on paper, e.g. "Marked: 120 × 80 mm".</summary>
    public string SelectionSizeText => Selection.IsEmpty
        ? ""
        : Text.Format(Strings.Selection_Size, ToMillimeters(Selection.Width * PreviewArea.Width), ToMillimeters(Selection.Height * PreviewArea.Height));

    /// <summary>True shows the preview in the middle; false shows the selected page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPage))]
    [NotifyCanExecuteChangedFor(nameof(BackToPreviewCommand))]
    public partial bool ShowPreview { get; set; } = true;

    /// <summary>True when the middle shows a scanned page (and not the crop marker on it).</summary>
    public bool ShowPage => !ShowPreview && SelectedPage is not null && !IsCropping;

    private static double ToMillimeters(double units) => units / ScanRegion.UnitsPerInch * 25.4;

    /// <summary>Scans the whole glass at low resolution, so the user can mark the area to scan.</summary>
    [RelayCommand(CanExecute = nameof(CanPreview))]
    private Task PreviewAsync() => RunAsync(() => Strings.Busy_Preview, async ct =>
    {
        var result = await _mediator.Send(new ScanPreviewCommand(SelectedScanner!.BaseUri), ct);
        PreviewImage = ToBitmap(result.Image);
        PreviewArea = result.Area;
        Selection = Rect.Empty;
        // A preview only makes sense for the glass, so switch to it.
        if (!IsPlaten) SelectedSource = Sources.FirstOrDefault(s => s.Value == ScanSource.Platen);
        ShowPreview = true;
    });

    private bool CanPreview() => CanScanAtAll() && Capabilities?.Platen is not null;

    /// <summary>Removes the marking.</summary>
    [RelayCommand]
    private void ClearSelection() => Selection = Rect.Empty;

    /// <summary>Shows the preview again instead of the selected page.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBackToPreview))]
    private void BackToPreview() => ShowPreview = true;

    private bool CanGoBackToPreview() => !ShowPreview;

    /// <summary>Going back to the preview leaves the crop marker: it belongs to the page.</summary>
    partial void OnShowPreviewChanged(bool value)
    {
        if (value) IsCropping = false;
    }

    /// <summary>
    /// Keeps the size choice in step with the marking: marking an area adds and selects "Marked area";
    /// removing it takes that choice away again and goes back to the remembered paper size.
    /// </summary>
    partial void OnSelectionChanged(Rect value)
    {
        if (!IsPlaten) return;
        var current = Sizes.FirstOrDefault(s => s.IsSelection);
        if (value.IsEmpty)
        {
            if (current is null) return;
            var wasSelected = SelectedSize == current;
            Sizes.Remove(current);
            if (wasSelected)
                SelectedSize = Sizes.FirstOrDefault(s => s.Key == _settings.PaperSize) ?? Sizes.FirstOrDefault();
        }
        else
        {
            if (current is null)
            {
                current = new SizeOption(SizeOption.SelectionKey, null, "Size_Selection");
                Sizes.Insert(0, current);
            }
            SelectedSize = current;
        }
    }

    /// <summary>Decodes the preview JPEG into a frozen bitmap that WPF can show from any thread.</summary>
    private static BitmapImage ToBitmap(byte[] jpeg)
    {
        using var stream = new MemoryStream(jpeg);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad; // read everything now, before the stream is disposed
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
