using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.ViewModels;

// A PDF's title, author and password, set in the "PDF details" part of the Save card.
public sealed partial class MainViewModel
{
    /// <summary>The PDF's title; empty uses the file name. Not remembered: it belongs to this document.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PdfDetailsSummary), nameof(HasPdfDetails))]
    public partial string PdfTitle { get; set; } = "";

    /// <summary>The PDF's author; remembered, as it is usually the same person or company every time.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PdfDetailsSummary), nameof(HasPdfDetails))]
    public partial string PdfAuthor { get; set; } = "";

    /// <summary>
    /// The password needed to open the PDF; empty for none. Never written to the settings file, so it is
    /// gone when the app closes, and a forgotten switch does not lock later documents.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PdfDetailsSummary), nameof(HasPdfPassword), nameof(HasPdfDetails))]
    public partial string PdfPassword { get; set; } = "";

    /// <summary>True when the next PDF gets a password (not for PDF/A, which must open without one).</summary>
    public bool HasPdfPassword => PdfPassword.Length > 0 && Format == DocumentFormat.Pdf;

    /// <summary>The password can only be used for plain PDF: PDF/A forbids encryption.</summary>
    public bool CanUsePdfPassword => Format == DocumentFormat.Pdf;

    /// <summary>True when any detail is set; the summary is shown under the expander then.</summary>
    public bool HasPdfDetails => IsPdfFormat && PdfDetailsSummary.Length > 0;

    /// <summary>"Title · Author · Password", shown under the expander, so set details are not forgotten.</summary>
    public string PdfDetailsSummary => string.Join(" · ", new[]
    {
        PdfTitle.Trim(), PdfAuthor.Trim(), HasPdfPassword ? Resources.Strings.Output_PdfPassword : ""
    }.Where(s => s.Length > 0));

    partial void OnPdfAuthorChanged(string value) => _settings.PdfAuthor = value.Trim();

    /// <summary>
    /// Write what was read from the document (kind, sender, sum, due date, KID, …) into the PDF's
    /// properties, so the archive can be searched and sorted by them. Remembered; on to begin with.
    /// </summary>
    [ObservableProperty]
    public partial bool WriteDocumentFacts { get; set; }

    partial void OnWriteDocumentFactsChanged(bool value) => _settings.WriteDocumentFacts = value;

    /// <summary>The details for the next PDF.</summary>
    private PdfDetails CurrentPdfDetails() => new(PdfTitle, PdfAuthor, HasPdfPassword ? PdfPassword : null);
}
