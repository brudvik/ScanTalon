using System.Collections.Concurrent;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Escl;

/// <summary>
/// eSCL client. The flow is: POST ScanSettings to /ScanJobs (201 + Location),
/// then GET {job}/NextDocument until 404. 503 means "not ready yet, ask again".
/// </summary>
internal sealed class EsclScannerClient(IHttpClientFactory httpClientFactory, ILogger<EsclScannerClient> logger) : IScannerClient
{
    public const string HttpClientName = "escl";

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan MaxWaitPerPage = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan MaxWaitForNewJob = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<Uri, ScannerCapabilities> _capabilities = new();

    public async Task<ScannerCapabilities> GetCapabilitiesAsync(Uri scanner, CancellationToken cancellationToken)
    {
        if (_capabilities.TryGetValue(scanner, out var cached)) return cached;

        var xml = await GetStringAsync(new Uri(scanner, "ScannerCapabilities"), cancellationToken);
        var capabilities = EsclXml.ParseCapabilities(xml);
        _capabilities[scanner] = capabilities;
        return capabilities;
    }

    public async Task<ScannerStatus> GetStatusAsync(Uri scanner, CancellationToken cancellationToken)
    {
        var xml = await GetStringAsync(new Uri(scanner, "ScannerStatus"), cancellationToken);
        return EsclXml.ParseStatus(xml);
    }

    public async IAsyncEnumerable<byte[]> ScanAsync(
        Uri scanner,
        ScanSettings settings,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var capabilities = await GetCapabilitiesAsync(scanner, cancellationToken);
        var input = capabilities.For(settings.Source)
                    ?? throw new DomainException(settings.Source == ScanSource.Feeder
                        ? "Skanneren har ingen dokumentmater."
                        : "Skanneren har ingen glassplate.");
        settings = settings with { Region = settings.Region.ClampTo(input.MaxWidth, input.MaxHeight) };

        var job = await CreateJobAsync(scanner, settings, capabilities.Version, cancellationToken);
        var finished = false;
        try
        {
            var pages = 0;
            while (true)
            {
                var page = await NextDocumentAsync(job, cancellationToken);
                if (page is null)
                {
                    finished = true;
                    if (pages == 0)
                        throw new DomainException(settings.Source == ScanSource.Feeder
                            ? "Ingen sider ble skannet. Ligger arkene riktig i materen?"
                            : "Skanneren leverte ikke noe bilde.");
                    yield break;
                }

                pages++;
                yield return page;

                // The glass gives one page. Some scanners keep the job open afterwards, so stop here and close it.
                if (settings.Source == ScanSource.Platen) yield break;
            }
        }
        finally
        {
            if (!finished)
            {
                // Close the job in the background: some scanners answer DELETE only once the scan head is back
                // (5+ seconds), and the page is already here. A next job waits for the scanner anyway.
                _ = DeleteJobAsync(job, TimeSpan.FromSeconds(30));
            }
        }
    }

    private async Task<Uri> CreateJobAsync(Uri scanner, ScanSettings settings, string version, CancellationToken cancellationToken)
    {
        var body = EsclXml.BuildScanSettings(settings, version);
        // Some scanners answer 503 for a few seconds after the previous job, even when their status already says Idle.
        var waitUntil = DateTime.UtcNow + MaxWaitForNewJob;

        while (true)
        {
            using var content = new StringContent(body, Encoding.UTF8, "text/xml");
            using var response = await Http().PostAsync(new Uri(scanner, "ScanJobs"), content, cancellationToken);

            switch (response.StatusCode)
            {
                case HttpStatusCode.Created when response.Headers.Location is { } location:
                    var job = location.IsAbsoluteUri ? location : new Uri(scanner, location);
                    logger.LogInformation("Skannejobb opprettet: {Job}", job);
                    return job;
                case HttpStatusCode.ServiceUnavailable when DateTime.UtcNow < waitUntil:
                    await Task.Delay(RetryDelay, cancellationToken);
                    continue;
                case HttpStatusCode.ServiceUnavailable or HttpStatusCode.Conflict:
                    throw new DomainException("Skanneren er opptatt. Prøv igjen om litt.");
                default:
                    var detail = await response.Content.ReadAsStringAsync(cancellationToken);
                    logger.LogWarning("ScanJobs svarte {Status}: {Body}", (int)response.StatusCode, detail);
                    throw new DomainException($"Skanneren avviste innstillingene (HTTP {(int)response.StatusCode}). Prøv en annen oppløsning eller størrelse.");
            }
        }
    }

    /// <returns>The next page, or null when the job has no more pages.</returns>
    private async Task<byte[]?> NextDocumentAsync(Uri job, CancellationToken cancellationToken)
    {
        var next = new Uri(job.ToString().TrimEnd('/') + "/NextDocument");
        var waitUntil = DateTime.UtcNow + MaxWaitPerPage;

        while (true)
        {
            using var response = await Http().GetAsync(next, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    return await response.Content.ReadAsByteArrayAsync(cancellationToken);
                case HttpStatusCode.NotFound or HttpStatusCode.Gone:
                    return null;
                case HttpStatusCode.ServiceUnavailable:
                    if (DateTime.UtcNow > waitUntil)
                        throw new DomainException("Skanneren svarte ikke i tide.");
                    await Task.Delay(RetryDelay, cancellationToken);
                    continue;
                case HttpStatusCode.Conflict:
                    throw new DomainException("Skanneren stoppet. Sjekk om papiret har satt seg fast.");
                default:
                    throw new DomainException($"Uventet svar fra skanneren (HTTP {(int)response.StatusCode}).");
            }
        }
    }

    private async Task DeleteJobAsync(Uri job, TimeSpan timeout)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeout);
            using var response = await Http().DeleteAsync(job, cts.Token);
            logger.LogInformation("Skannejobb avsluttet: {Job} ({Status})", job, (int)response.StatusCode);
        }
        catch (Exception ex)
        {
            // The job ends on its own on the scanner; failing to close it is not worth bothering the user with.
            logger.LogInformation("Kunne ikke avslutte skannejobb {Job}: {Message}", job, ex.Message);
        }
    }

    private async Task<string> GetStringAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            return await Http().GetStringAsync(uri, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new DomainException($"Får ikke kontakt med skanneren på {uri.Host}: {ex.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DomainException($"Skanneren på {uri.Host} svarte ikke.");
        }
    }

    private HttpClient Http() => httpClientFactory.CreateClient(HttpClientName);
}
