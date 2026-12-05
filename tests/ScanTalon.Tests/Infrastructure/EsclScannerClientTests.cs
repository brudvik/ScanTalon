using System.Net;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;
using Microsoft.Extensions.Logging.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Covers the eSCL job flow of <see cref="EsclScannerClient"/> against a fake scanner: creating a job
/// (with retries while the scanner is busy), polling NextDocument through 503s until 404, the platen
/// single-page behaviour, and that abandoned or cancelled jobs are ended with a DELETE.
/// </summary>
/// <remarks>
/// These behaviours mirror quirks seen on a real scanner, which cannot be part of an automated
/// test, so they are pinned down here. The capabilities come from a recording of that scanner.
/// </remarks>
public class EsclScannerClientTests
{
    /// <summary>Base address of the fake scanner; the host name never resolves, as no real request is made.</summary>
    private static readonly Uri Scanner = new("http://scanner.test/eSCL/");

    /// <summary>The job URI the fake scanner hands out in its Location header.</summary>
    private const string Job = "http://scanner.test/eSCL/ScanJobs/abc";

    /// <summary>ScannerCapabilities as recorded from a real scanner (reports eSCL version 2.9).</summary>
    private static readonly string Capabilities =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample-scanner-capabilities.xml"));

    /// <summary>
    /// Plays back canned responses and records what was asked. It is both the HTTP handler and the
    /// <see cref="IHttpClientFactory"/>, so the client under test talks to it without any network.
    /// </summary>
    /// <param name="nextDocument">
    /// The answers to successive GET NextDocument requests, in order; once they run out, NextDocument
    /// answers 404 (no more pages), as a real scanner does at the end of a job.
    /// </param>
    private sealed class FakeScanner(params Func<HttpRequestMessage, HttpResponseMessage>[] nextDocument) : HttpMessageHandler, IHttpClientFactory
    {
        /// <summary>Index of the next canned NextDocument answer.</summary>
        private int _next;

        /// <summary>How many times POST /ScanJobs answers 503 before accepting the job.</summary>
        public int BusyJobAttempts { get; init; }

        /// <summary>Thread-safe log, because the DELETE arrives from a background task.</summary>
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _requests = new();

        /// <summary>Every request so far as "METHOD /path", in order.</summary>
        public IReadOnlyList<string> Requests => _requests.ToArray();

        /// <summary>The ScanSettings XML of the accepted POST /ScanJobs, or null when none was accepted.</summary>
        public string? PostedSettings { get; private set; }

        /// <summary>A client over this handler; the handler is not disposed with it, so it can be reused per request.</summary>
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        /// <summary>Routes a request by method and path to the matching canned answer.</summary>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _requests.Enqueue($"{request.Method} {request.RequestUri!.AbsolutePath}");
            var path = request.RequestUri.AbsolutePath;

            if (path.EndsWith("/ScannerCapabilities"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Capabilities) };

            if (request.Method == HttpMethod.Post && path.EndsWith("/ScanJobs"))
            {
                // The POST was already logged above, so the first BusyJobAttempts posts get 503.
                if (Requests.Count(r => r.StartsWith("POST")) <= BusyJobAttempts) return Busy();
                PostedSettings = await request.Content!.ReadAsStringAsync(cancellationToken);
                var created = new HttpResponseMessage(HttpStatusCode.Created);
                created.Headers.Location = new Uri(Job);
                return created;
            }

            if (path.EndsWith("/NextDocument"))
                return _next < nextDocument.Length ? nextDocument[_next++](request) : new HttpResponseMessage(HttpStatusCode.NotFound);

            if (request.Method == HttpMethod.Delete)
                return new HttpResponseMessage(HttpStatusCode.OK);

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    /// <summary>The job is closed in the background (fire-and-forget), so poll for up to 2 seconds for the DELETE.</summary>
    private static async Task AssertJobDeleted(FakeScanner fake)
    {
        for (var i = 0; i < 100 && !fake.Requests.Contains("DELETE /eSCL/ScanJobs/abc"); i++) await Task.Delay(20);
        Assert.Contains("DELETE /eSCL/ScanJobs/abc", fake.Requests);
    }

    /// <summary>A NextDocument answer with a tiny "JPEG" (the SOI marker plus <paramref name="marker"/>) to tell pages apart.</summary>
    private static HttpResponseMessage Image(byte marker) => new(HttpStatusCode.OK) { Content = new ByteArrayContent([0xFF, 0xD8, marker]) };

    /// <summary>503 Service Unavailable: "not ready yet, ask again".</summary>
    private static HttpResponseMessage Busy() => new(HttpStatusCode.ServiceUnavailable);

    /// <summary>A colour A4 document scan at 300 dpi from <paramref name="source"/>.</summary>
    private static ScanSettings Settings(ScanSource source) =>
        new(source, ColorMode.Color, 300, ScanIntent.Document, PaperSize.A4.ToRegion());

    /// <summary>Enumerates the scan to the end and returns all pages.</summary>
    private static async Task<List<byte[]>> Collect(IAsyncEnumerable<byte[]> pages)
    {
        var list = new List<byte[]>();
        await foreach (var page in pages) list.Add(page);
        return list;
    }

    [Fact]
    public async Task Platen_waits_while_busy_takes_one_page_and_closes_the_job()
    {
        var fake = new FakeScanner(_ => Busy(), _ => Image(1));
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);

        var pages = await Collect(client.ScanAsync(Scanner, Settings(ScanSource.Platen), CancellationToken.None));

        // Only one page, although the fake would answer more: the client must not ask again on the platen.
        Assert.Single(pages);
        Assert.Contains("<pwg:InputSource>Platen</pwg:InputSource>", fake.PostedSettings);
        // The version the scanner reported is echoed in the settings.
        Assert.Contains("<pwg:Version>2.9</pwg:Version>", fake.PostedSettings);
        await AssertJobDeleted(fake);
    }

    [Fact]
    public async Task Feeder_yields_every_page_until_the_scanner_says_there_are_no_more()
    {
        var fake = new FakeScanner(_ => Image(1), _ => Busy(), _ => Image(2), _ => Image(3));
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);

        var pages = await Collect(client.ScanAsync(Scanner, Settings(ScanSource.Feeder), CancellationToken.None));

        Assert.Equal([1, 2, 3], pages.Select(p => (int)p[2]));
        // The scanner ended the job itself (404), so there is nothing to delete.
        Assert.DoesNotContain(fake.Requests, r => r.StartsWith("DELETE"));
    }

    [Fact]
    public async Task New_job_is_retried_while_the_scanner_still_finishes_the_previous_one()
    {
        var fake = new FakeScanner(_ => Image(1)) { BusyJobAttempts = 2 };
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);

        var pages = await Collect(client.ScanAsync(Scanner, Settings(ScanSource.Platen), CancellationToken.None));

        Assert.Single(pages);
        // Two 503s, then the accepted third attempt.
        Assert.Equal(3, fake.Requests.Count(r => r.StartsWith("POST")));
    }

    [Fact]
    public async Task Empty_feeder_job_is_reported()
    {
        // No canned pages: the first NextDocument already answers 404.
        var fake = new FakeScanner();
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);

        await Assert.ThrowsAsync<DomainException>(() => Collect(client.ScanAsync(Scanner, Settings(ScanSource.Feeder), CancellationToken.None)));
    }

    [Fact]
    public async Task Cancelling_returns_at_once_and_still_closes_the_job()
    {
        // After the first page the scanner keeps answering 503, so only cancellation can end the wait.
        var fake = new FakeScanner(_ => Image(1), _ => Busy(), _ => Busy(), _ => Busy(), _ => Busy());
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);
        using var cts = new CancellationTokenSource();

        var pages = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in client.ScanAsync(Scanner, Settings(ScanSource.Feeder), cts.Token))
            {
                pages++;
                cts.Cancel();
            }
        });

        Assert.Equal(1, pages);
        await AssertJobDeleted(fake);
    }

    [Fact]
    public async Task Abandoning_a_feeder_scan_cancels_the_job()
    {
        var fake = new FakeScanner(_ => Image(1), _ => Image(2));
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);

        // Stopping after the first page disposes the enumerator, which must end the job on the scanner.
        await foreach (var _ in client.ScanAsync(Scanner, Settings(ScanSource.Feeder), CancellationToken.None))
            break;

        await AssertJobDeleted(fake);
    }

    [Fact]
    public async Task Duplex_on_a_one_sided_feeder_is_refused_before_any_job_is_created()
    {
        // The recorded scanner's feeder is simplex only.
        var fake = new FakeScanner(_ => Image(1));
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            Collect(client.ScanAsync(Scanner, Settings(ScanSource.Feeder) with { Duplex = true }, CancellationToken.None)));

        Assert.Equal(ErrorCode.DuplexNotSupported, error.Code);
        Assert.DoesNotContain(fake.Requests, r => r.StartsWith("POST"));
    }
}
