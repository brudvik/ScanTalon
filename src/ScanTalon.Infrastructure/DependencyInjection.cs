using ScanTalon.Application.Abstractions;
using ScanTalon.Infrastructure.Escl;
using ScanTalon.Infrastructure.Pdf;
using ScanTalon.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace ScanTalon.Infrastructure;

/// <summary>
/// Registers the infrastructure implementations of the application's abstractions
/// (scanner client and discovery for network and Windows scanners, page storage, image analysis, OCR and PDF export).
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds the scanner clients (eSCL and WIA) and discovery, the disk page store, the Windows imaging and OCR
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

        // Network scanners (eSCL) and scanners installed in Windows (WIA, e.g. USB) behind one client
        // and one discovery; the router picks the implementation from the scanner's address.
        services.AddSingleton<EsclScannerClient>();
        services.AddSingleton<Wia.WiaScannerClient>();
        services.AddSingleton<IScannerClient, ScannerClientRouter>();
        services.AddSingleton<EsclDiscovery>();
        services.AddSingleton<Wia.WiaDiscovery>();
        services.AddSingleton<IScannerDiscovery, CombinedScannerDiscovery>();
        // One store per run; the journal works in its folder.
        services.AddSingleton<DiskPageStore>();
        services.AddSingleton<IPageStore>(sp => sp.GetRequiredService<DiskPageStore>());
        services.AddSingleton<ISessionJournal, SessionJournal>();
        services.AddSingleton<IPdfExporter, PdfSharpExporter>();
        services.AddSingleton<IImageExporter, Imaging.ImageFileExporter>();
        services.AddSingleton<IWordExporter, Text.DocxWriter>();
        services.AddSingleton<ISeparatorSheets, Separators.QrSeparatorSheets>();
        services.AddSingleton<IFileImporter, Imaging.FileImporter>();
        services.AddSingleton<IPhotoCropper, Imaging.PhotoCropper>();
        services.AddSingleton<IPageFlattener, Imaging.WindowsPageFlattener>();
        // Scans that arrive in a folder, from the scanner's own "Scan to network folder".
        services.AddSingleton<IFolderInbox, Storage.FolderInbox>();
        services.AddSingleton<IPageImageProcessor, Imaging.WindowsPageImageProcessor>();
        services.AddSingleton<ITextRecognizer, Ocr.WindowsTextRecognizer>();
        // "Scan to computer" from the scanner's panel (WS-Scan); the device is on the local network, so it answers quickly.
        services.AddHttpClient(Wsd.WsdScannerPanel.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<IScannerPanel, Wsd.WsdScannerPanel>();
        // Handing saved documents on: programs, web addresses (uploads may be large and servers far away) and folders.
        // Redirects are not followed: one would carry the user's headers, the signed body and the files to another host.
        services.AddHttpClient(SaveActions.HttpAction.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(100))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddSingleton<SaveActions.ProgramAction>();
        services.AddSingleton<SaveActions.HttpAction>();
        services.AddSingleton<SaveActions.CopyAction>();
        services.AddSingleton<SaveActions.MailAction>();
        services.AddSingleton<ISaveActionRunner, SaveActions.SaveActionRunner>();
        // The ones whose receiver could not be reached, kept on disk until they are tried again.
        services.AddSingleton<ISaveActionQueueStore, SaveActionQueueStore>();
        services.AddSingleton<ISaveActionLogStore, SaveActionLogStore>();
        return services;
    }
}
