using ScanTalon.Domain;

namespace ScanTalon.Infrastructure.Escl;

// The HTTP plumbing of the eSCL client: getting a client from the factory and turning network
// failures into domain errors. Kept apart from the protocol flow in EsclScannerClient.cs.
internal sealed partial class EsclScannerClient
{
    /// <summary>GETs an XML resource; a non-success status counts as unreachable.</summary>
    private Task<string> GetStringAsync(Uri uri, CancellationToken cancellationToken) =>
        CallAsync(uri, http => http.GetStringAsync(uri, cancellationToken), cancellationToken);

    /// <summary>Runs one HTTP call, turning network failures into domain errors the app can show.</summary>
    /// <param name="uri">The URI called, named in the error.</param>
    /// <param name="call">The call, given a client from the factory.</param>
    /// <param name="cancellationToken">The caller's token, to tell its cancellation apart from a timeout.</param>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.ScannerUnreachable"/> on a connection error;
    /// <see cref="ErrorCode.ScannerNoAnswer"/> when the HttpClient timeout expired.
    /// </exception>
    private async Task<T> CallAsync<T>(Uri uri, Func<HttpClient, Task<T>> call, CancellationToken cancellationToken)
    {
        try
        {
            return await call(Http());
        }
        catch (HttpRequestException ex)
        {
            throw new DomainException(ErrorCode.ScannerUnreachable, uri.Host, ex.Message);
        }
        // HttpClient reports its own timeout as a TaskCanceledException; tell that apart from the caller cancelling.
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DomainException(ErrorCode.ScannerNoAnswer, uri.Host);
        }
    }

    /// <summary>
    /// Gets an <see cref="HttpClient"/> from the factory per call, as recommended: the factory pools the
    /// handlers, so this is cheap and DNS changes are picked up.
    /// </summary>
    private HttpClient Http() => httpClientFactory.CreateClient(HttpClientName);
}
