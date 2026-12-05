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

    /// <summary>The pages before a glass scan that will be cut into photos; null when nothing will be cut.</summary>
    /// <param name="cancellationToken">Cancels the query.</param>
    private async Task<IReadOnlySet<Guid>?> PagesBeforeGlassScanAsync(CancellationToken cancellationToken)
    {
        if (!CutOutPhotos || IsFeeder) return null;
        var document = await _mediator.Send(new GetDocumentQuery(), cancellationToken);
        return document.Pages.Select(p => p.Id).ToHashSet();
    }

    /// <summary>Cuts out the photos on the page just scanned from the glass, when that is turned on.</summary>
    /// <param name="before">The pages before the scan (see <see cref="PagesBeforeGlassScanAsync"/>); null to do nothing.</param>
    /// <param name="cancellationToken">Cancels the work; the scanned page then stays whole.</param>
    /// <returns>True when photos were found and a message was shown.</returns>
    /// <remarks>
    /// The new page is found by comparing with the pages before the scan, not by position: pages can be
    /// moved while the scan runs, and a page the user already had must never be cut up.
    /// </remarks>
    private async Task<bool> CutOutPhotosAfterScanAsync(IReadOnlySet<Guid>? before, CancellationToken cancellationToken)
    {
        if (before is null) return false;
        var document = await _mediator.Send(new GetDocumentQuery(), cancellationToken);
        if (document.Pages.Where(p => !before.Contains(p.Id)).ToList() is not [var scanned]) return false;

        SetBusyText(() => Strings.Busy_CropPhotos);
        var count = await _mediator.Send(new CropPhotosCommand(scanned.Id), cancellationToken);
        ShowPhotosResult(count, reportNone: false);
        return count > 0;
    }

    /// <summary>"3 photos were cut out", or (when asked by hand) why nothing happened.</summary>
    private void ShowPhotosResult(int count, bool reportNone)
    {
        if (count > 0)
            ShowUndoable(() => Strings.Msg_PhotosCut_Title, () => Text.Plural(count, null, Strings.Msg_PhotosCut_One, Strings.Msg_PhotosCut_Many));
        else if (reportNone)
            ShowInfo(() => Strings.Msg_NoPhotos_Title, () => Strings.Msg_NoPhotos);
    }
}
