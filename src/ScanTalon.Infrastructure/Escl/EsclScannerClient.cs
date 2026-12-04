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
/// Talks to a network scanner over eSCL (AirScan/Mopria), the plain HTTP + XML protocol that
/// most current network scanners speak.
/// </summary>
/// <remarks>
/// <para>The protocol flow, relative to the scanner's base address (normally <c>http://host/eSCL/</c>):</para>
/// <list type="number">
/// <item><c>GET ScannerCapabilities</c>: sources, resolutions, colour modes and maximum sizes.</item>
/// <item><c>POST ScanJobs</c> with a ScanSettings document: answers <c>201 Created</c> with the job's URI in
/// the <c>Location</c> header.</item>
/// <item><c>GET {job}/NextDocument</c> repeatedly: <c>200</c> with one page (JPEG) each time,
/// <c>503</c> while the page is not ready yet (ask again after a short delay), and <c>404</c> when the job
/// has no more pages.</item>
/// <item><c>DELETE {job}</c> cancels or ends the job.</item>
/// </list>
/// <para>Scanner quirks this client works around (seen on real hardware):</para>
/// <list type="bullet">
/// <item>A platen (glass) job stays "Processing" after its single page instead of answering 404, so the client
/// stops after one page and ends the job itself.</item>
/// <item>Some scanners answer DELETE only after the scan head has travelled back (5 seconds or more), so DELETE is
/// sent fire-and-forget in the background rather than making the user wait for it.</item>
/// <item>POST ScanJobs answers 503 for a few seconds after the previous job, even when ScannerStatus already says
/// Idle, so creating a job is retried for up to 30 seconds.</item>
/// </list>
/// </remarks>
internal sealed class EsclScannerClient(IHttpClientFactory httpClientFactory, ILogger<EsclScannerClient> logger) : IScannerClient
{
    /// <summary>Name of the <see cref="HttpClient"/> configuration registered in <see cref="DependencyInjection"/>.</summary>
    public const string HttpClientName = "escl";

    /// <summary>Pause between attempts when the scanner answers 503 (busy / page not ready).</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(750);

    /// <summary>How long one page may stay "not ready" (503) before the scan is given up as timed out.</summary>
    private static readonly TimeSpan MaxWaitPerPage = TimeSpan.FromMinutes(3);

    /// <summary>How long job creation is retried while the scanner still answers 503 after a previous job.</summary>
    private static readonly TimeSpan MaxWaitForNewJob = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Capabilities per scanner base address. They describe the hardware and do not change while the app runs,
    /// so they are fetched once; every scan needs them to validate the source and clamp the region.
    /// </summary>
    private readonly ConcurrentDictionary<Uri, ScannerCapabilities> _capabilities = new();

    /// <summary>Reads (and caches) what the scanner can do, from <c>GET ScannerCapabilities</c>.</summary>
    /// <param name="scanner">The scanner's eSCL base address, ending in a slash.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The parsed capabilities; a cached copy after the first successful call.</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.ScannerUnreachable"/> or <see cref="ErrorCode.ScannerNoAnswer"/> when the scanner cannot be reached.
    /// </exception>
    public async Task<ScannerCapabilities> GetCapabilitiesAsync(Uri scanner, CancellationToken cancellationToken)
    {
        if (_capabilities.TryGetValue(scanner, out var cached)) return cached;

        var xml = await GetStringAsync(new Uri(scanner, "ScannerCapabilities"), cancellationToken);
        var capabilities = EsclXml.ParseCapabilities(xml);
        _capabilities[scanner] = capabilities;
        return capabilities;
    }

    /// <summary>Reads the scanner's current state and whether paper is in the feeder, from <c>GET ScannerStatus</c>. Never cached.</summary>
    /// <param name="scanner">The scanner's eSCL base address, ending in a slash.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The parsed status.</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.ScannerUnreachable"/> or <see cref="ErrorCode.ScannerNoAnswer"/> when the scanner cannot be reached.
    /// </exception>
    public async Task<ScannerStatus> GetStatusAsync(Uri scanner, CancellationToken cancellationToken)
    {
        var xml = await GetStringAsync(new Uri(scanner, "ScannerStatus"), cancellationToken);
        return EsclXml.ParseStatus(xml);
    }

    /// <summary>
    /// Runs one scan job and yields each page as JPEG bytes as soon as the scanner delivers it:
    /// one page from the platen, or every page in the feeder.
    /// </summary>
    /// <param name="scanner">The scanner's eSCL base address, ending in a slash.</param>
    /// <param name="settings">What to scan. The region is clamped to the chosen source's maximum size first.</param>
    /// <param name="cancellationToken">Cancels the scan; the job is then ended on the scanner.</param>
    /// <returns>The pages, in scan order.</returns>
    /// <exception cref="DomainException">
    /// The scanner has no such source (<see cref="ErrorCode.NoFeeder"/>, <see cref="ErrorCode.NoPlaten"/>), is busy,
    /// rejected the settings, timed out, stopped (e.g. paper jam) or delivered no page at all
    /// (<see cref="ErrorCode.NoPagesFromFeeder"/>, <see cref="ErrorCode.NoImageReceived"/>).
    /// </exception>
    /// <remarks>
    /// If the caller stops enumerating early, cancels, or an error occurs, the job is ended with a background
    /// DELETE. When the scanner itself reported the end of the job (404), no DELETE is needed.
    /// </remarks>
    public async IAsyncEnumerable<byte[]> ScanAsync(
        Uri scanner,
        ScanSettings settings,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var capabilities = await GetCapabilitiesAsync(scanner, cancellationToken);
        var input = capabilities.For(settings.Source)
                    ?? throw new DomainException(settings.Source == ScanSource.Feeder ? ErrorCode.NoFeeder : ErrorCode.NoPlaten);
        // A region larger than the source (e.g. Letter on an A4-wide feeder) would be rejected or cropped
        // unpredictably by the scanner, so keep it within what the source reports.
        settings = settings with { Region = settings.Region.ClampTo(input.MaxWidth, input.MaxHeight) };

        var job = await CreateJobAsync(scanner, settings, capabilities.Version, cancellationToken);
        // True once the scanner has said the job is over (404/410); then it needs no DELETE.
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
                        throw new DomainException(settings.Source == ScanSource.Feeder ? ErrorCode.NoPagesFromFeeder : ErrorCode.NoImageReceived);
                    yield break;
                }

                pages++;
                yield return page;

                // The glass gives one page. Some scanners keep the job "Processing" afterwards instead of answering
                // 404, so asking for another page would only wait for the timeout: stop here and end the job.
                if (settings.Source == ScanSource.Platen) yield break;
            }
        }
        finally
        {
            // Runs on normal completion, on exceptions, and when the consumer disposes the enumerator early.
            if (!finished)
            {
                // End the job in the background: some scanners answer DELETE only once the scan head is back
                // (5+ seconds), and the page is already here. A next job waits for the scanner anyway
                // (see the 503 retry in CreateJobAsync). Exceptions are handled inside DeleteJobAsync.
                _ = DeleteJobAsync(job, TimeSpan.FromSeconds(30));
            }
        }
    }

    /// <summary>Creates a scan job with <c>POST ScanJobs</c>, retrying while the scanner is still busy with the previous one.</summary>
    /// <param name="scanner">The scanner's eSCL base address.</param>
    /// <param name="settings">The settings to send, already clamped to the source.</param>
    /// <param name="version">The eSCL version the scanner reported; it is echoed in the ScanSettings document.</param>
    /// <param name="cancellationToken">Cancels the request and the waiting between attempts.</param>
    /// <returns>The absolute URI of the new job (from the <c>Location</c> header).</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.ScannerBusy"/> when the scanner stays busy (503 for 30 s, or 409 Conflict);
    /// <see cref="ErrorCode.SettingsRejected"/> for any other answer, e.g. 400 for settings it does not support.
    /// </exception>
    private async Task<Uri> CreateJobAsync(Uri scanner, ScanSettings settings, string version, CancellationToken cancellationToken)
    {
        var body = EsclXml.BuildScanSettings(settings, version);
        // Some scanners answer 503 for a few seconds after the previous job (e.g. while the head returns after a
        // background DELETE), even when their status already says Idle. Retry for a while before calling it busy.
        var waitUntil = DateTime.UtcNow + MaxWaitForNewJob;

        while (true)
        {
            // A fresh content object per attempt, disposed together with its response.
            using var content = new StringContent(body, Encoding.UTF8, "text/xml");
            var jobs = new Uri(scanner, "ScanJobs");
            using var response = await CallAsync(jobs, http => http.PostAsync(jobs, content, cancellationToken), cancellationToken);

            switch (response.StatusCode)
            {
                case HttpStatusCode.Created when response.Headers.Location is { } location:
                    // Scanners differ: some send an absolute URI, others only a path ("/eSCL/ScanJobs/{id}").
                    var job = location.IsAbsoluteUri ? location : new Uri(scanner, location);
                    logger.LogInformation("Scan job created: {Job}", job);
                    return job;
                case HttpStatusCode.ServiceUnavailable when DateTime.UtcNow < waitUntil:
                    await Task.Delay(RetryDelay, cancellationToken);
                    continue;
                case HttpStatusCode.ServiceUnavailable or HttpStatusCode.Conflict:
                    throw new DomainException(ErrorCode.ScannerBusy);
                default:
                    // The body often explains a rejection (unsupported resolution, region, format); log it for diagnosis.
                    var detail = await response.Content.ReadAsStringAsync(cancellationToken);
                    logger.LogWarning("ScanJobs answered {Status}: {Body}", (int)response.StatusCode, detail);
                    throw new DomainException(ErrorCode.SettingsRejected, (int)response.StatusCode);
            }
        }
    }

    /// <summary>Fetches the job's next page with <c>GET {job}/NextDocument</c>, waiting while the scanner answers 503.</summary>
    /// <param name="job">The job URI from <see cref="CreateJobAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the request and the waiting between attempts.</param>
    /// <returns>The next page, or null when the job has no more pages (404, or 410 Gone on some scanners).</returns>
    /// <exception cref="DomainException">
    /// <see cref="ErrorCode.ScannerTimedOut"/> when the page is not ready within <see cref="MaxWaitPerPage"/>;
    /// <see cref="ErrorCode.ScannerStopped"/> on 409 (the job was stopped on the scanner itself);
    /// <see cref="ErrorCode.UnexpectedResponse"/> for any other status.
    /// </exception>
    private async Task<byte[]?> NextDocumentAsync(Uri job, CancellationToken cancellationToken)
    {
        // Built by string because the job URI usually has no trailing slash: new Uri(job, "NextDocument")
        // would replace the job id instead of appending to it.
        var next = new Uri(job.ToString().TrimEnd('/') + "/NextDocument");
        var waitUntil = DateTime.UtcNow + MaxWaitPerPage;

        while (true)
        {
            // Headers first: the status decides what to do, and the body (the page) can be large.
            using var response = await CallAsync(next, http => http.GetAsync(next, HttpCompletionOption.ResponseHeadersRead, cancellationToken), cancellationToken);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    // The page itself may take a while to arrive, so the connection can still drop here.
                    return await CallAsync(next, _ => response.Content.ReadAsByteArrayAsync(cancellationToken), cancellationToken);
                case HttpStatusCode.NotFound or HttpStatusCode.Gone:
                    return null;
                case HttpStatusCode.ServiceUnavailable:
                    // Not ready yet: the scanner is still moving the head or feeding the paper.
                    if (DateTime.UtcNow > waitUntil)
                        throw new DomainException(ErrorCode.ScannerTimedOut);
                    await Task.Delay(RetryDelay, cancellationToken);
                    continue;
                case HttpStatusCode.Conflict:
                    throw new DomainException(ErrorCode.ScannerStopped);
                default:
                    throw new DomainException(ErrorCode.UnexpectedResponse, (int)response.StatusCode);
            }
        }
    }

    /// <summary>
    /// Ends a job with <c>DELETE {job}</c>. Meant to be started without awaiting: it never throws and only logs.
    /// </summary>
    /// <param name="job">The job URI.</param>
    /// <param name="timeout">
    /// How long to wait for the answer. Deliberately independent of the scan's cancellation token,
    /// which is usually already cancelled when this runs.
    /// </param>
    private async Task DeleteJobAsync(Uri job, TimeSpan timeout)
    {
        try
        {
            using var cts = new CancellationTokenSource(timeout);
            using var response = await Http().DeleteAsync(job, cts.Token);
            logger.LogInformation("Scan job ended: {Job} ({Status})", job, (int)response.StatusCode);
        }
        catch (Exception ex)
        {
            // The job also ends on its own on the scanner; failing to close it is not worth bothering the user with.
            logger.LogInformation("Could not end scan job {Job}: {Message}", job, ex.Message);
        }
    }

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
