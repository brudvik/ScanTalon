using ScanTalon.Domain.Documents;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.Application.Abstractions;

/// <summary>Talks to one network scanner.</summary>
public interface IScannerClient
{
    Task<ScannerCapabilities> GetCapabilitiesAsync(Uri scanner, CancellationToken cancellationToken);

    Task<ScannerStatus> GetStatusAsync(Uri scanner, CancellationToken cancellationToken);

    /// <summary>
    /// Runs one scan job and yields each page as JPEG bytes as soon as the scanner delivers it.
    /// The job is cancelled on the scanner when the enumeration is cancelled or abandoned.
    /// </summary>
    IAsyncEnumerable<byte[]> ScanAsync(Uri scanner, ScanSettings settings, CancellationToken cancellationToken);
}

public interface IScannerDiscovery
{
    Task<IReadOnlyList<ScannerInfo>> DiscoverAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>Keeps scanned images on disk so large documents do not live in memory.</summary>
public interface IPageStore
{
    Task<string> SaveAsync(byte[] image, CancellationToken cancellationToken);

    /// <summary>A fresh path in the store for an image someone else writes (e.g. a straightened copy).</summary>
    string NewPath();

    void Delete(string imagePath);
}

/// <summary>A scanned page, plus the text found on it when the PDF should be searchable.</summary>
public sealed record ExportPage(ScannedPage Page, RecognizedText? Text);

public interface IPdfExporter
{
    Task ExportAsync(IReadOnlyList<ExportPage> pages, string path, CancellationToken cancellationToken);
}

/// <param name="IsBlank">Nothing on the page but paper (noise, dust and faint show-through from the other side are ignored).</param>
/// <param name="SkewDegrees">How far the content is turned clockwise; rotate by the negative to straighten. 0 when unsure.</param>
public sealed record ImageAnalysis(bool IsBlank, double SkewDegrees);

public interface IPageImageProcessor
{
    Task<ImageAnalysis> AnalyzeAsync(string imagePath, CancellationToken cancellationToken);

    /// <summary>Writes a copy of the image turned clockwise by <paramref name="degrees"/> (same size, white corners).</summary>
    Task RotateAsync(string sourcePath, string targetPath, double degrees, int resolution, CancellationToken cancellationToken);
}

/// <summary>A recognized word. Coordinates are pixels in the page as shown (after the page's rotation).</summary>
public sealed record RecognizedWord(string Text, double X, double Y, double Width, double Height);

/// <param name="ImageWidth">Width in pixels of the page as shown (after rotation) that the word coordinates refer to.</param>
public sealed record RecognizedText(int ImageWidth, int ImageHeight, IReadOnlyList<RecognizedWord> Words);

public sealed record OcrLanguage(string Tag, string Name)
{
    public override string ToString() => Name;
}

public interface ITextRecognizer
{
    IReadOnlyList<OcrLanguage> Languages { get; }

    /// <summary>The best default: Norwegian when installed, otherwise the user's own language, otherwise the first.</summary>
    OcrLanguage? DefaultLanguage { get; }

    /// <param name="rotation">The page's rotation (0/90/180/270); text is read on the page as shown.</param>
    Task<RecognizedText> RecognizeAsync(string imagePath, int rotation, string languageTag, CancellationToken cancellationToken);
}

/// <summary>The document currently being built. Access it through <see cref="Lock"/>.</summary>
public interface IDocumentSession
{
    ScanDocument Document { get; }

    object Lock { get; }
}
