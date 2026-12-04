using ScanTalon.Application.Abstractions;
using ScanTalon.Infrastructure.Escl;
using ScanTalon.Infrastructure.Pdf;
using ScanTalon.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace ScanTalon.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddScannerInfrastructure(this IServiceCollection services)
    {
        // NextDocument can take a while for a 600 dpi page; the client itself limits waiting on 503.
        services.AddHttpClient(EsclScannerClient.HttpClientName, client => client.Timeout = TimeSpan.FromMinutes(5));

        services.AddSingleton<IScannerClient, EsclScannerClient>();
        services.AddSingleton<IScannerDiscovery, EsclDiscovery>();
        services.AddSingleton<IPageStore, DiskPageStore>();
        services.AddSingleton<IPdfExporter, PdfSharpExporter>();
        services.AddSingleton<IPageImageProcessor, Imaging.WindowsPageImageProcessor>();
        services.AddSingleton<ITextRecognizer, Ocr.WindowsTextRecognizer>();
        return services;
    }
}
