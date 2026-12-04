using System.Diagnostics;
using ScanTalon.Domain;
using MediatR;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Application.Behaviors;

/// <summary>Logs every command and query with its duration and outcome.</summary>
/// <typeparam name="TRequest">The command or query type.</typeparam>
/// <typeparam name="TResponse">What the request returns.</typeparam>
/// <remarks>
/// Registered as an open MediatR pipeline behaviour, so it wraps every handler in the application.
/// The outcome decides the log level: a cancellation is the user's choice (information), a
/// <see cref="DomainException"/> is an expected refusal such as an empty feeder (warning, without a
/// stack trace), and anything else is a bug or an unexpected failure (error, with the exception).
/// Exceptions are always rethrown; this behaviour only observes.
/// </remarks>
internal sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    /// <summary>Runs the rest of the pipeline and logs how long it took and how it ended.</summary>
    /// <param name="request">The command or query.</param>
    /// <param name="next">The next behaviour, or the handler itself.</param>
    /// <param name="cancellationToken">The request's cancellation token; MediatR gives the handler the same token.</param>
    /// <returns>The handler's response, unchanged.</returns>
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var name = typeof(TRequest).Name;
        // Queries run often (the UI polls the scanner status every few seconds); only commands are
        // worth the log at normal level. The naming convention (…Query / …Command) decides.
        var level = name.EndsWith("Query", StringComparison.Ordinal) ? LogLevel.Debug : LogLevel.Information;
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var response = await next();
            logger.Log(level, "{Request} succeeded in {Elapsed} ms", name, stopwatch.ElapsedMilliseconds);
            return response;
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("{Request} cancelled after {Elapsed} ms", name, stopwatch.ElapsedMilliseconds);
            throw;
        }
        catch (DomainException ex)
        {
            logger.LogWarning("{Request} refused: {Message}", name, ex.Message);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{Request} failed after {Elapsed} ms", name, stopwatch.ElapsedMilliseconds);
            throw;
        }
    }
}
