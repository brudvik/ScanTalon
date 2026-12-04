using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Behaviors;
using ScanTalon.Application.Documents;
using Microsoft.Extensions.DependencyInjection;

namespace ScanTalon.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddScannerApplication(this IServiceCollection services)
    {
        services.AddSingleton<IDocumentSession, DocumentSession>();
        services.AddSingleton<Scanning.PagePostProcessor>();
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
        });
        return services;
    }
}
