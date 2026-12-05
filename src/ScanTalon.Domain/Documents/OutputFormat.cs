namespace ScanTalon.Domain.Documents;

/// <summary>The kind of file the document is saved as.</summary>
public enum DocumentFormat
{
    /// <summary>One PDF with a page per scanned page; optionally searchable.</summary>
    Pdf,

    /// <summary>
    /// A PDF/A-1b file for long-term archiving: fonts embedded, colours defined, metadata included, no
    /// transparency. Archives and public offices often ask for it.
    /// </summary>
    PdfA,

    /// <summary>One JPEG file per page; photos and sharing.</summary>
    Jpeg,

    /// <summary>One PNG file per page; lossless, larger.</summary>
    Png,

    /// <summary>One multi-page TIFF file; lossless, read by archive and fax software.</summary>
    Tiff
}

/// <summary>How much the page images are compressed when saved, trading quality for file size.</summary>
public enum ImageQuality
{
    /// <summary>The images exactly as the scanner delivered them; nothing is recompressed.</summary>
    Original,

    /// <summary>Recompressed at a lower JPEG quality: about half the size, hardly visible on text.</summary>
    Balanced,

    /// <summary>At most 150 dpi and strongly compressed: for e-mail, still readable on screen.</summary>
    Small
}

/// <summary>Facts about the <see cref="DocumentFormat"/>s that several layers need.</summary>
public static class DocumentFormats
{
    /// <summary>True for the PDF formats: they can be searchable and hold many pages in one file.</summary>
    /// <param name="format">The format.</param>
    public static bool IsPdf(this DocumentFormat format) => format is DocumentFormat.Pdf or DocumentFormat.PdfA;

    /// <summary>True for formats that store images without loss, where the JPEG quality has no meaning.</summary>
    /// <param name="format">The format.</param>
    public static bool IsLossless(this DocumentFormat format) => format is DocumentFormat.Png or DocumentFormat.Tiff;

    /// <summary>True when the whole document goes into one file (PDF and TIFF); false for one file per page.</summary>
    /// <param name="format">The format.</param>
    public static bool IsSingleFile(this DocumentFormat format) => format is not (DocumentFormat.Jpeg or DocumentFormat.Png);

    /// <summary>The file extension, with the dot: <c>.pdf</c>, <c>.jpg</c>, <c>.png</c> or <c>.tif</c>.</summary>
    /// <param name="format">The format.</param>
    public static string Extension(this DocumentFormat format) => format switch
    {
        DocumentFormat.Jpeg => ".jpg",
        DocumentFormat.Png => ".png",
        DocumentFormat.Tiff => ".tif",
        _ => ".pdf"
    };
}

/// <summary>Whether, and where, a scanned stack is split into several files when it is saved.</summary>
public enum SplitMode
{
    /// <summary>The whole document goes into one file.</summary>
    None,

    /// <summary>
    /// A blank page starts a new file, and is left out. Meant for one-sided scanning: two-sided
    /// documents have blank backs, which would split them too.
    /// </summary>
    BlankPages,

    /// <summary>
    /// A separator sheet printed from the app (it carries a QR code) starts a new file, and is left out,
    /// together with its blank back when scanned two-sided.
    /// </summary>
    SeparatorSheets
}
