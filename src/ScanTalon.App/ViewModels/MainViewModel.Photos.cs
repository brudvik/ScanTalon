using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Commands;
using ScanTalon.Application.Documents.Queries;

namespace ScanTalon.App.ViewModels;

// Photos laid side by side on the glass: cutting them out as pages of their own, by hand or after
// every glass scan.
public sealed partial class MainViewModel
{
    /// <summary>After each scan from the glass, cut out the photos on it as separate pages.</summary>
    [ObservableProperty]
    public partial bool CutOutPhotos { get; set; }

    partial void OnCutOutPhotosChanged(bool value) => _settings.CutOutPhotos = value;

    /// <summary>Cuts the photos on the selected page out as pages of their own.</summary>
    [RelayCommand(CanExecute = nameof(CanStraighten))]
    private Task CropPhotosAsync() => RunAsync(() => Strings.Busy_CropPhotos, async ct =>
    {
        var count = await _mediator.Send(new CropPhotosCommand(SelectedPage!.Id), ct);
        ShowPhotosResult(count, reportNone: true);
    }, blocking: false);

    /// <summary>Cuts out the photos on the page just scanned from the glass, when that is turned on.</summary>
    /// <param name="cancellationToken">Cancels the work; the scanned page then stays whole.</param>
    /// <returns>True when photos were found and a message was shown.</returns>
    private async Task<bool> CutOutPhotosAfterScanAsync(CancellationToken cancellationToken)
    {
        if (!CutOutPhotos || IsFeeder) return false;
        var document = await _mediator.Send(new GetDocumentQuery(), cancellationToken);
        if (document.Pages.Count == 0) return false;

        SetBusyText(() => Strings.Busy_CropPhotos);
        var count = await _mediator.Send(new CropPhotosCommand(document.Pages[^1].Id), cancellationToken);
        ShowPhotosResult(count, reportNone: false);
        return count > 0;
    }

    /// <summary>"3 photos were cut out", or (when asked by hand) why nothing happened.</summary>
    private void ShowPhotosResult(int count, bool reportNone)
    {
        if (count > 0)
            ShowSuccess(() => Strings.Msg_PhotosCut_Title, () => Text.Plural(count, null, Strings.Msg_PhotosCut_One, Strings.Msg_PhotosCut_Many));
        else if (reportNone)
            ShowInfo(() => Strings.Msg_NoPhotos_Title, () => Strings.Msg_NoPhotos);
    }
}
