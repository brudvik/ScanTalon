using ScanTalon.Domain.Documents;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Application.Scanning.Commands;
using ScanTalon.Domain.Scanning;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// Post-processing: straightening crooked pages, removing blank pages and recognising text for a
// searchable PDF. The work itself happens in the application layer; this part holds the switches.
public sealed partial class MainViewModel
{
    /// <summary>Straighten crooked pages right after they are scanned.</summary>
    [ObservableProperty]
    public partial bool Straighten { get; set; }

    /// <summary>Drop blank pages when scanning from the feeder.</summary>
    [ObservableProperty]
    public partial bool RemoveBlankPages { get; set; }

    /// <summary>Recognise text when saving, and put it invisibly in the PDF.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOcrLanguage))]
    public partial bool SearchablePdf { get; set; }

    /// <summary>The OCR language to make a PDF searchable with; null when the PDF is not to be searchable.</summary>
    private string? SearchableLanguage => SearchablePdf && IsPdfFormat ? SelectedOcrLanguage?.Tag : null;

    /// <summary>Languages the Windows text recognition has installed.</summary>
    public ObservableCollection<OcrLanguage> OcrLanguages { get; } = [];

    /// <summary>The language text is recognised in.</summary>
    [ObservableProperty]
    public partial OcrLanguage? SelectedOcrLanguage { get; set; }

    /// <summary>True when Windows can recognise text in at least one language.</summary>
    public bool HasOcr => OcrLanguages.Count > 0;

    /// <summary>
    /// The language choice is only worth showing when there is more than one. It is shown even with
    /// every text switch off: copying the text, the file name and turning pages upright use it too.
    /// </summary>
    public bool ShowOcrLanguage => OcrLanguages.Count > 1;

    partial void OnStraightenChanged(bool value) => _settings.Straighten = value;

    partial void OnRemoveBlankPagesChanged(bool value) => _settings.RemoveBlankPages = value;

    partial void OnSearchablePdfChanged(bool value)
    {
        _settings.SearchablePdf = value;
        _ = UpdateSizeEstimateAsync();
    }

    partial void OnSelectedOcrLanguageChanged(OcrLanguage? value)
    {
        if (value is not null) _settings.OcrLanguage = value.Tag;
        ScheduleReadAhead();
    }

    /// <summary>Asks which OCR languages exist and selects the remembered one (or Norwegian, or the Windows language).</summary>
    private async Task LoadOcrLanguagesAsync()
    {
        try
        {
            var result = await _mediator.Send(new GetOcrLanguagesQuery());
            foreach (var language in result.Languages) OcrLanguages.Add(language);
            SelectedOcrLanguage = OcrLanguages.FirstOrDefault(l => l.Tag == _settings.OcrLanguage) ?? result.Default;
        }
        catch (Exception ex)
        {
            // Without OCR the PDF is still saved, just not searchable.
            _logger.LogWarning(ex, "Windows text recognition is not available");
        }
        if (!HasOcr) SearchablePdf = false;
        OnPropertyChanged(nameof(HasOcr));
        OnPropertyChanged(nameof(CanMakeSearchable));
        OnPropertyChanged(nameof(ShowOcrLanguage));
        TurnPagesUprightCommand.NotifyCanExecuteChanged();
        CopyTextCommand.NotifyCanExecuteChanged();
        SaveTextCommand.NotifyCanExecuteChanged();
        OpenSearchCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The post-processing to apply to the next scan.</summary>
    /// <remarks>
    /// Blank pages are only removed from the feeder: on the glass the user placed one sheet on purpose.
    /// Photos are never straightened: they have no text lines to measure the angle by, and a tilted
    /// horizon in a photo is not a scanning error.
    /// </remarks>
    private ScanOptions CurrentScanOptions() => new(
        // When the stack is split at blank pages, those pages are the separators and must be kept.
        RemoveBlankPages: RemoveBlankPages && IsFeeder && Split != SplitMode.BlankPages,
        Straighten: Straighten && SelectedIntent?.Value != ScanIntent.Photo,
        UprightLanguage: TurnsUpright ? SelectedOcrLanguage?.Tag : null);

    /// <summary>"2 blank pages removed, 1 page straightened.", or null when post-processing did nothing.</summary>
    private static string? PostProcessingSummary(ScanResult result)
    {
        var parts = new List<string>();
        if (result.BlankPagesRemoved > 0)
            parts.Add(Text.Plural(result.BlankPagesRemoved, null, Strings.Msg_BlankRemoved_One, Strings.Msg_BlankRemoved_Many));
        if (result.PagesStraightened > 0)
            parts.Add(Text.Plural(result.PagesStraightened, null, Strings.Msg_Straightened_One, Strings.Msg_Straightened_Many));
        return parts.Count == 0 ? null : string.Join(", ", parts) + ".";
    }
}
