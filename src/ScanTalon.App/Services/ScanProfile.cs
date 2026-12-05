using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.App.Services;

/// <summary>
/// A named set of choices for a kind of job ("Receipt", "Photo", or one the user saved), so a job
/// that differs from the last one is set up with one click.
/// </summary>
/// <remarks>
/// A profile holds what the user would otherwise change by hand between kinds of job: where the paper
/// goes, colour, resolution, size, the post-processing and how the result is saved. When the scanner
/// cannot do what a profile asks (no feeder, no 600 dpi), the nearest it can do is chosen.
/// </remarks>
/// <param name="Name">The name the user gave; for built-in profiles, the fallback when <paramref name="NameKey"/> is not found.</param>
/// <param name="NameKey">Resource key of a built-in profile's name, so it follows the app's language; null for the user's own.</param>
public sealed record ScanProfile(
    string Name,
    string? NameKey,
    ScanSource Source,
    ColorMode ColorMode,
    int Resolution,
    ScanIntent Intent,
    string PaperSize,
    bool Duplex,
    bool Straighten,
    bool RemoveBlankPages,
    bool SearchablePdf,
    bool CutOutPhotos,
    DocumentFormat Format,
    ImageQuality Quality,
    SplitMode Split,
    string FileNamePattern)
{
    /// <summary>True for the profiles that come with the app; they cannot be deleted.</summary>
    public bool IsBuiltIn => NameKey is not null;

    /// <summary>The built-in profiles: letters and forms, receipts, and photos.</summary>
    /// <remarks>
    /// Documents go through the feeder in gray at 300 dpi: sharp text, small files, and searchable.
    /// Receipts are small, curl and are often thermal paper, so they go on the glass. They are not cut
    /// out: white paper on the white lid cannot be told apart from it. Photos are scanned in colour at 600 dpi, never straightened (a horizon may
    /// lean on purpose) and saved as JPEG at full quality.
    /// </remarks>
    public static IReadOnlyList<ScanProfile> BuiltIn { get; } =
    [
        new("Document", "Profile_Document", ScanSource.Feeder, ColorMode.Grayscale, 300, ScanIntent.Document, "A4",
            Duplex: false, Straighten: true, RemoveBlankPages: true, SearchablePdf: true, CutOutPhotos: false,
            DocumentFormat.Pdf, ImageQuality.Balanced, SplitMode.None, FileNameTemplate.Default),
        new("Receipt", "Profile_Receipt", ScanSource.Platen, ColorMode.Grayscale, 300, ScanIntent.Document, "full",
            Duplex: false, Straighten: false, RemoveBlankPages: false, SearchablePdf: true, CutOutPhotos: false,
            DocumentFormat.Pdf, ImageQuality.Balanced, SplitMode.None, FileNameTemplate.Default),
        new("Photo", "Profile_Photo", ScanSource.Platen, ColorMode.Color, 600, ScanIntent.Photo, "full",
            Duplex: false, Straighten: false, RemoveBlankPages: false, SearchablePdf: false, CutOutPhotos: true,
            DocumentFormat.Jpeg, ImageQuality.Original, SplitMode.None, "{date} {time}")
    ];
}
