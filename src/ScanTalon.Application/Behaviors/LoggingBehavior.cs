using System.Diagnostics;
using ScanTalon.Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Behaviors;

/// <summary>Logs every command and query with its duration and outcome.</summary>
internal sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var name = typeof(TRequest).Name;
        // Queries run often (status every few seconds); only commands are worth the log at normal level.
        var level = name.EndsWith("Query", StringComparison.Ordinal) ? LogLevel.Debug : LogLevel.Information;
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var response = await next();
            logger.Log(level, "{Request} OK på {Elapsed} ms", name, stopwatch.ElapsedMilliseconds);
            return response;
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("{Request} avbrutt etter {Elapsed} ms", name, stopwatch.ElapsedMilliseconds);
            throw;
        }
        catch (DomainException ex)
        {
            logger.LogWarning("{Request} avvist: {Message}", name, ex.Message);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{Request} feilet etter {Elapsed} ms", name, stopwatch.ElapsedMilliseconds);
            throw;
        }
    }
}
