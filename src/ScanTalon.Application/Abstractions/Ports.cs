using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.Application.Abstractions;

/// <summary>
/// Talks to scanners: network scanners over eSCL (AirScan), and scanners installed in Windows through
/// WIA (USB scanners). The scanner's address (<see cref="ScannerInfo.BaseUri"/>) says which.
/// </summary>
/// <remarks>
/// <para>
/// The method documentation describes the eSCL resources, which the app was modelled on; the WIA
/// implementation provides the same information from the Windows scanner service.
/// </para>
/// <para>
/// Failures the user can act on (scanner unreachable, busy, feeder empty, settings refused, …) are
/// thrown as <see cref="ScanTalon.Domain.DomainException"/>; anything else is a bug or an unexpected
/// condition and surfaces as an ordinary exception.
/// </para>
/// </remarks>
public interface IScannerClient
{
    /// <summary>Reads what the scanner can do (<c>GET /eSCL/ScannerCapabilities</c>).</summary>
    /// <param name="scanner">The scanner's eSCL root (see <see cref="ScannerInfo.BaseUri"/>).</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The sources, sizes, resolutions and colour modes the scanner supports.</returns>
    Task<ScannerCapabilities> GetCapabilitiesAsync(Uri scanner, CancellationToken cancellationToken);

    /// <summary>Reads the scanner's current state and whether the feeder has paper (<c>GET /eSCL/ScannerStatus</c>).</summary>
    /// <param name="scanner">The scanner's eSCL root.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A snapshot of the status.</returns>
    Task<ScannerStatus> GetStatusAsync(Uri scanner, CancellationToken cancellationToken);

    /// <summary>
    /// Runs one scan job and yields each page as JPEG bytes as soon as the scanner delivers it.
    /// The job is cancelled on the scanner when the enumeration is cancelled or abandoned.
    /// </summary>
    /// <param name="scanner">The scanner's eSCL root.</param>
    /// <param name="settings">Source, colour mode, resolution, intent and area of the job.</param>
    /// <param name="cancellationToken">Stops the job; the scanner is told to cancel it (<c>DELETE</c> on the job).</param>
    /// <returns>
    /// One JPEG per page: a single page from the glass, every loaded sheet (one side each) from the feeder.
    /// The enumeration ends when the scanner answers 404 to <c>NextDocument</c>.
    /// </returns>
    /// <remarks>
    /// Callers should consume pages promptly but may do work between them (saving, post-processing):
    /// the next page is only requested when the enumerator moves on.
    /// </remarks>
    IAsyncEnumerable<byte[]> ScanAsync(Uri scanner, ScanSettings settings, CancellationToken cancellationToken);
}

/// <summary>Finds scanners: on the local network (eSCL) and installed in Windows (WIA).</summary>
public interface IScannerDiscovery
{
    /// <summary>
    /// Looks for scanners advertising eSCL over mDNS (Bonjour, <c>_uscan._tcp</c> and <c>_uscans._tcp</c>)
    /// and lists the scanners installed in Windows.
    /// </summary>
    /// <param name="timeout">How long to listen for answers.</param>
    /// <param name="cancellationToken">Stops the search early.</param>
    /// <returns>The scanners found, without duplicates; empty when none answered.</returns>
    Task<IReadOnlyList<ScannerInfo>> DiscoverAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>Keeps scanned images on disk so large documents do not live in memory.</summary>
/// <remarks>
/// A page in the document holds only the path of its image (see <see cref="ScannedPage.ImagePath"/>).
/// Whoever removes a page from the document, or replaces its image, deletes the old file here.
/// </remarks>
public interface IPageStore
{
    /// <summary>Writes an image to a new file in the store.</summary>
    /// <param name="image">The JPEG bytes as received from the scanner.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The path of the new file.</returns>
    Task<string> SaveAsync(byte[] image, CancellationToken cancellationToken);

    /// <summary>A fresh path in the store for an image someone else writes (e.g. a straightened copy).</summary>
    /// <returns>A path that does not exist yet; nothing is created.</returns>
    string NewPath();

    /// <summary>Deletes an image file from the store.</summary>
    /// <param name="imagePath">The file to delete.</param>
    /// <remarks>
    /// Never throws for a file that cannot be deleted (it may still be shown in the UI); such files are
    /// cleaned up later. Paths outside the store are ignored, so a bad path cannot delete user files.
    /// </remarks>
    void Delete(string imagePath);
}

/// <summary>The result of analysing a scanned image for blank-page removal and straightening.</summary>
/// <param name="IsBlank">Nothing on the page but paper (noise, dust and faint show-through from the other side are ignored).</param>
/// <param name="SkewDegrees">How far the content is turned clockwise; rotate by the negative to straighten. 0 when unsure.</param>
public sealed record ImageAnalysis(bool IsBlank, double SkewDegrees);

/// <summary>Pixel work on scanned images: analysis and rotation by arbitrary angles.</summary>
public interface IPageImageProcessor
{
    /// <summary>Checks whether the image is blank and measures how skewed its content is.</summary>
    /// <param name="imagePath">The JPEG file to analyse.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>The analysis; the skew comes from a projection profile of the content.</returns>
    Task<ImageAnalysis> AnalyzeAsync(string imagePath, CancellationToken cancellationToken);

    /// <summary>Writes a copy of the image turned clockwise by <paramref name="degrees"/> (same size, white corners).</summary>
    /// <param name="sourcePath">The image to rotate; left untouched.</param>
    /// <param name="targetPath">Where to write the rotated JPEG (usually from <see cref="IPageStore.NewPath"/>).</param>
    /// <param name="degrees">Clockwise angle; negative turns counter-clockwise.</param>
    /// <param name="resolution">Dots per inch to record in the new file, so the physical page size is kept.</param>
    /// <param name="cancellationToken">Cancels the rotation.</param>
    /// <remarks>
    /// The canvas keeps its size rather than growing to fit the turned image: a page is only straightened
    /// by a few degrees, and a page that changed size would no longer match the paper format.
    /// </remarks>
    Task RotateAsync(string sourcePath, string targetPath, double degrees, int resolution, CancellationToken cancellationToken);

    /// <summary>Writes a cleaned-up copy of the image: white paper, or only black and white.</summary>
    /// <param name="sourcePath">The image; left untouched.</param>
    /// <param name="targetPath">Where to write the cleaned JPEG.</param>
    /// <param name="mode">How to clean it up.</param>
    /// <param name="resolution">Dots per inch, recorded in the new file and used to size the neighbourhood for black and white.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    Task CleanAsync(string sourcePath, string targetPath, ScanTalon.Domain.Scanning.CleanupMode mode, int resolution, CancellationToken cancellationToken);

    /// <summary>Writes a copy of the part of the image to keep, at full resolution.</summary>
    /// <param name="sourcePath">The image; left untouched.</param>
    /// <param name="targetPath">Where to write the cropped JPEG.</param>
    /// <param name="area">The part to keep, in fractions of the image as stored (not as shown).</param>
    /// <param name="resolution">Dots per inch, recorded in the new file so the cropped page keeps its physical size.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    Task CropAsync(string sourcePath, string targetPath, ScanTalon.Domain.Documents.PageArea area, int resolution, CancellationToken cancellationToken);

    /// <summary>Writes a copy of the image with an area wiped clean in the colour of the paper around it.</summary>
    /// <param name="sourcePath">The image; left untouched.</param>
    /// <param name="targetPath">Where to write the new JPEG.</param>
    /// <param name="area">The part to wipe, in fractions of the image as stored (not as shown).</param>
    /// <param name="resolution">Dots per inch, recorded in the new file.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    Task EraseAsync(string sourcePath, string targetPath, ScanTalon.Domain.Documents.PageArea area, int resolution, CancellationToken cancellationToken);

    /// <summary>
    /// Finds punched filing holes along the edges of the image and fills them in the colour of the paper;
    /// writes the result to <paramref name="targetPath"/> only when holes were found.
    /// </summary>
    /// <param name="sourcePath">The image; left untouched.</param>
    /// <param name="targetPath">Where to write the new JPEG when holes were found.</param>
    /// <param name="resolution">Dots per inch: tells how large a hole is in pixels.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The number of holes filled; 0 leaves no file behind.</returns>
    Task<int> RemovePunchHolesAsync(string sourcePath, string targetPath, int resolution, CancellationToken cancellationToken);
}

/// <summary>A recognized word. Coordinates are pixels in the page as shown (after the page's rotation).</summary>
/// <param name="Text">The word.</param>
/// <param name="X">Left edge of the word's bounding box.</param>
/// <param name="Y">Top edge of the word's bounding box.</param>
/// <param name="Width">Width of the bounding box.</param>
/// <param name="Height">Height of the bounding box; the PDF export sizes the invisible text from it.</param>
public sealed record RecognizedWord(string Text, double X, double Y, double Width, double Height);

/// <summary>The text recognized on one page.</summary>
/// <param name="ImageWidth">Width in pixels of the page as shown (after rotation) that the word coordinates refer to.</param>
/// <param name="ImageHeight">Height in pixels of the page as shown (after rotation) that the word coordinates refer to.</param>
/// <param name="Words">The words in reading order.</param>
/// <remarks>
/// The size is given explicitly because the recognizer may work on a scaled-down copy; the exporter
/// maps the coordinates onto the PDF page by the ratio of this size to the page size.
/// </remarks>
public sealed record RecognizedText(int ImageWidth, int ImageHeight, IReadOnlyList<RecognizedWord> Words);

/// <summary>A language text can be recognized in.</summary>
/// <param name="Tag">BCP-47 language tag, e.g. <c>nb-NO</c>; passed to <see cref="ITextRecognizer.RecognizeAsync"/>.</param>
/// <param name="Name">The language's name for display, in that language (e.g. <c>English (United States)</c>).</param>
public sealed record OcrLanguage(string Tag, string Name)
{
    /// <summary>Returns <see cref="Name"/>, so a combo box can show the record directly.</summary>
    public override string ToString() => Name;
}

/// <summary>Optical character recognition, used to make exported PDFs searchable.</summary>
public interface ITextRecognizer
{
    /// <summary>The languages installed on this computer (Windows OCR language packs).</summary>
    IReadOnlyList<OcrLanguage> Languages { get; }

    /// <summary>The best default: Norwegian when installed, otherwise the user's own language, otherwise the first.</summary>
    /// <remarks>Null when no OCR language is installed; searchable export is then not possible.</remarks>
    OcrLanguage? DefaultLanguage { get; }

    /// <summary>Recognizes the text on a scanned page.</summary>
    /// <param name="imagePath">The page's image file.</param>
    /// <param name="rotation">The page's rotation (0/90/180/270); text is read on the page as shown.</param>
    /// <param name="languageTag">The <see cref="OcrLanguage.Tag"/> to recognize.</param>
    /// <param name="cancellationToken">Cancels the recognition.</param>
    /// <returns>The words with coordinates on the page as shown.</returns>
    /// <exception cref="ScanTalon.Domain.DomainException">
    /// <see cref="ScanTalon.Domain.ErrorCode.OcrLanguageMissing"/> when the language pack is not installed.
    /// </exception>
    Task<RecognizedText> RecognizeAsync(string imagePath, int rotation, string languageTag, CancellationToken cancellationToken);

    /// <summary>How far a page must be turned for its text to read upright.</summary>
    /// <param name="imagePath">The page's image file.</param>
    /// <param name="rotation">The page's current rotation (0/90/180/270).</param>
    /// <param name="languageTag">The <see cref="OcrLanguage.Tag"/> to read with.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Degrees clockwise to add (0, 90, 180 or 270); 0 when the page has too little text to tell.</returns>
    Task<int> FindUprightTurnAsync(string imagePath, int rotation, string languageTag, CancellationToken cancellationToken);
}

/// <summary>The document currently being built. Access it through <see cref="Lock"/>.</summary>
/// <remarks>
/// <para>
/// There is one session for the whole application (a singleton), shared by the UI and by handlers
/// that run on background threads, e.g. a scan adding pages while the user rotates another one.
/// <see cref="ScanDocument"/> is not thread safe, so every read or change of <see cref="Document"/>
/// happens inside <c>lock (session.Lock)</c>.
/// </para>
/// <para>
/// Keep the lock short: never await, scan, or touch the disk while holding it. Handlers copy what they
/// need under the lock and do the slow work afterwards.
/// </para>
/// </remarks>
public interface IDocumentSession
{
    /// <summary>The document; only use it while holding <see cref="Lock"/>.</summary>
    ScanDocument Document { get; }

    /// <summary>The object to lock on while reading or changing <see cref="Document"/>.</summary>
    object Lock { get; }
}
