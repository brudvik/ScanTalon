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

    void Delete(string imagePath);
}

public interface IPdfExporter
{
    Task ExportAsync(IReadOnlyList<ScannedPage> pages, string path, CancellationToken cancellationToken);
}

/// <summary>The document currently being built. Access it through <see cref="Lock"/>.</summary>
public interface IDocumentSession
{
    ScanDocument Document { get; }

    object Lock { get; }
}
