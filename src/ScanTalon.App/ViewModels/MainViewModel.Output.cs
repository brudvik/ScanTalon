using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Queries;
using ScanTalon.Domain.Documents;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// How the document is saved: the format, the image quality, and an estimate of the file size.
public sealed partial class MainViewModel
{
    /// <summary>Counts estimate requests, so a slow answer to an older request never replaces a newer one.</summary>
    private int _estimateVersion;

    /// <summary>The formats the document can be saved in.</summary>
    public IReadOnlyList<Option<DocumentFormat>> Formats { get; } =
    [
        new(DocumentFormat.Pdf, "Format_Pdf"),
        new(DocumentFormat.PdfA, "Format_PdfA"),
        new(DocumentFormat.Jpeg, "Format_Jpeg"),
        new(DocumentFormat.Png, "Format_Png"),
        new(DocumentFormat.Tiff, "Format_Tiff")
    ];

    /// <summary>The image qualities, from as scanned to smallest.</summary>
    public IReadOnlyList<Option<ImageQuality>> Qualities { get; } =
    [
        new(ImageQuality.Original, "Quality_Original"),
        new(ImageQuality.Balanced, "Quality_Balanced"),
        new(ImageQuality.Small, "Quality_Small")
    ];

    /// <summary>The chosen format.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPdfFormat), nameof(CanMakeSearchable))]
    public partial Option<DocumentFormat>? SelectedFormat { get; set; }

    /// <summary>The chosen image quality.</summary>
    [ObservableProperty]
    public partial Option<ImageQuality>? SelectedQuality { get; set; }

    /// <summary>"About 2.4 MB", or empty while there are no pages or the estimate is not known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSizeEstimate))]
    public partial string SizeEstimate { get; set; } = "";

    /// <summary>True when there is an estimate to show.</summary>
    public bool HasSizeEstimate => SizeEstimate.Length > 0;

    /// <summary>The format to save in; PDF until the user picks another.</summary>
    private DocumentFormat Format => SelectedFormat?.Value ?? DocumentFormat.Pdf;

    /// <summary>The quality to save with.</summary>
    private ImageQuality Quality => SelectedQuality?.Value ?? ImageQuality.Original;

    /// <summary>True for PDF and PDF/A: only those can be searchable.</summary>
    public bool IsPdfFormat => Format.IsPdf();

    /// <summary>The "searchable" switch is available when Windows has an OCR language and the format is a PDF.</summary>
    public bool CanMakeSearchable => HasOcr && IsPdfFormat;

    /// <summary>Selects the remembered format and quality; called once at start-up.</summary>
    private void LoadOutputSettings()
    {
        SelectedFormat = Formats.FirstOrDefault(f => f.Value == _settings.Format) ?? Formats[0];
        SelectedQuality = Qualities.FirstOrDefault(q => q.Value == _settings.Quality) ?? Qualities[0];
    }

    partial void OnSelectedFormatChanged(Option<DocumentFormat>? value)
    {
        if (value is not null) _settings.Format = value.Value;
        OnPropertyChanged(nameof(FileNameExample)); // the extension changes
        OnPropertyChanged(nameof(CanUsePdfPassword));
        OnPropertyChanged(nameof(HasPdfPassword));
        OnPropertyChanged(nameof(PdfDetailsSummary));
        OnPropertyChanged(nameof(HasPdfDetails));
        _ = UpdateSizeEstimateAsync();
    }

    partial void OnSelectedQualityChanged(Option<ImageQuality>? value)
    {
        if (value is not null) _settings.Quality = value.Value;
        _ = UpdateSizeEstimateAsync();
    }

    /// <summary>
    /// Asks for a new size estimate after the pages or the choices changed. One page is encoded to
    /// measure the format, so this takes a moment; only the answer to the latest request is shown.
    /// </summary>
    private async Task UpdateSizeEstimateAsync()
    {
        var version = ++_estimateVersion;
        if (Pages.Count == 0)
        {
            SizeEstimate = "";
            return;
        }
        try
        {
            var pageCount = Pages.Count;
            var format = Format;
            var bytes = await _mediator.Send(new EstimateSizeQuery(format, Quality, SearchablePdf && IsPdfFormat));
            if (version != _estimateVersion) return;
            SizeEstimate = bytes is not { } size ? ""
                : format.IsSingleFile() || pageCount == 1
                    ? Text.Format(Strings.Output_Estimate, Text.FileSize(size))
                    : Text.Format(Strings.Output_EstimateFiles, Text.FileSize(size), pageCount);
        }
        catch (Exception ex)
        {
            // Only a hint: without it the user can still save.
            _logger.LogInformation("Could not estimate the file size: {Message}", ex.Message);
            if (version == _estimateVersion) SizeEstimate = "";
        }
    }
}
