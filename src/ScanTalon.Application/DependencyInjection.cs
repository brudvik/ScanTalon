using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Behaviors;
using ScanTalon.Application.Documents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ScanTalon.Application;

/// <summary>Registers the application layer in the dependency injection container.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Adds the document session, the page post-processor, MediatR with every handler in this assembly,
    /// and the logging pipeline behaviour.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <remarks>
    /// The ports in <see cref="Abstractions"/> (scanner client, page store, PDF exporter, …) are not
    /// registered here; the infrastructure layer provides them.
    /// </remarks>
    public static IServiceCollection AddScannerApplication(this IServiceCollection services)
    {
        // One document for the whole application, shared by the UI and background scans.
        services.AddSingleton<IDocumentSession, DocumentSession>();
        services.AddSingleton<Scanning.PagePostProcessor>();
        // Caches that live for the session: recognized text per page, and measured compression ratios.
        services.AddSingleton<PageTextReader>();
        // The actions after saving that wait to be tried again; one queue, kept on disk.
        services.AddSingleton<Documents.Actions.SaveActionQueue>();
        services.AddSingleton<Documents.Actions.SaveActionLog>();
        services.AddSingleton<DocumentHistory>();
        services.AddSingleton<Documents.Queries.SizeMeasurements>();
        services.AddTransient<Documents.StackSplitter>();
        // The clock, so file names with today's date can be tested with a fixed one.
        services.TryAddSingleton(TimeProvider.System);
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
            cfg.AddOpenBehavior(typeof(HistoryBehavior<,>));
        });
        return services;
    }
}
