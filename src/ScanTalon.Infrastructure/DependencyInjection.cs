using ScanTalon.Application.Abstractions;
using ScanTalon.Infrastructure.Escl;
using ScanTalon.Infrastructure.Pdf;
using ScanTalon.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace ScanTalon.Infrastructure;

/// <summary>
/// Registers the infrastructure implementations of the application's abstractions
/// (scanner client and discovery, page storage, image analysis, OCR and PDF export).
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds the eSCL scanner client, mDNS discovery, the disk page store, the Windows imaging and OCR
    /// services and the PDFsharp exporter to <paramref name="services"/>.
    /// </summary>
    /// <param name="services">The service collection of the host.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    /// <remarks>
    /// All services are singletons: they are stateless or hold caches that should live as long as the
    /// app (scanner capabilities per address, OCR engines per language). The page store also cleans up
    /// leftovers from earlier runs when it is created, which must happen only once.
    /// </remarks>
    public static IServiceCollection AddScannerInfrastructure(this IServiceCollection services)
    {
        // A 600 dpi page can take well over a minute before NextDocument returns its body, so the
        // HttpClient timeout is generous. Waiting while the scanner answers 503 ("not ready yet")
        // is limited separately by the client itself, per page.
        // Scanners on HTTPS (_uscans) present self-signed certificates; LocalCertificatePolicy accepts
        // those only from hosts on the local network.
        services.AddHttpClient(EsclScannerClient.HttpClientName, client => client.Timeout = TimeSpan.FromMinutes(5))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (request, _, _, errors) => LocalCertificatePolicy.Accept(request.RequestUri, errors)
            });

        services.AddSingleton<IScannerClient, EsclScannerClient>();
        services.AddSingleton<IScannerDiscovery, EsclDiscovery>();
        services.AddSingleton<IPageStore, DiskPageStore>();
        services.AddSingleton<IPdfExporter, PdfSharpExporter>();
        services.AddSingleton<IPageImageProcessor, Imaging.WindowsPageImageProcessor>();
        services.AddSingleton<ITextRecognizer, Ocr.WindowsTextRecognizer>();
        return services;
    }
}
