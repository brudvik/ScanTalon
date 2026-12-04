using System.Net;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;
using Microsoft.Extensions.Logging.Abstractions;

namespace ScanTalon.Tests.Infrastructure;

public class EsclScannerClientTests
{
    private static readonly Uri Scanner = new("http://scanner.test/eSCL/");
    private const string Job = "http://scanner.test/eSCL/ScanJobs/abc";

    private static readonly string Capabilities =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample-scanner-capabilities.xml"));

    /// <summary>Plays back canned responses and records what was asked.</summary>
    private sealed class FakeScanner(params Func<HttpRequestMessage, HttpResponseMessage>[] nextDocument) : HttpMessageHandler, IHttpClientFactory
    {
        private int _next;

        /// <summary>How many times POST /ScanJobs answers 503 before accepting the job.</summary>
        public int BusyJobAttempts { get; init; }

        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _requests = new();

        public IReadOnlyList<string> Requests => _requests.ToArray();

        public string? PostedSettings { get; private set; }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _requests.Enqueue($"{request.Method} {request.RequestUri!.AbsolutePath}");
            var path = request.RequestUri.AbsolutePath;

            if (path.EndsWith("/ScannerCapabilities"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Capabilities) };

            if (request.Method == HttpMethod.Post && path.EndsWith("/ScanJobs"))
            {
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

    /// <summary>The job is closed in the background, so wait a moment for the DELETE.</summary>
    private static async Task AssertJobDeleted(FakeScanner fake)
    {
        for (var i = 0; i < 100 && !fake.Requests.Contains("DELETE /eSCL/ScanJobs/abc"); i++) await Task.Delay(20);
        Assert.Contains("DELETE /eSCL/ScanJobs/abc", fake.Requests);
    }

    private static HttpResponseMessage Image(byte marker) => new(HttpStatusCode.OK) { Content = new ByteArrayContent([0xFF, 0xD8, marker]) };

    private static HttpResponseMessage Busy() => new(HttpStatusCode.ServiceUnavailable);

    private static ScanSettings Settings(ScanSource source) =>
        new(source, ColorMode.Color, 300, ScanIntent.Document, PaperSize.A4.ToRegion());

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

        Assert.Single(pages);
        Assert.Contains("<pwg:InputSource>Platen</pwg:InputSource>", fake.PostedSettings);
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
        Assert.DoesNotContain(fake.Requests, r => r.StartsWith("DELETE"));
    }

    [Fact]
    public async Task New_job_is_retried_while_the_scanner_still_finishes_the_previous_one()
    {
        var fake = new FakeScanner(_ => Image(1)) { BusyJobAttempts = 2 };
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);

        var pages = await Collect(client.ScanAsync(Scanner, Settings(ScanSource.Platen), CancellationToken.None));

        Assert.Single(pages);
        Assert.Equal(3, fake.Requests.Count(r => r.StartsWith("POST")));
    }

    [Fact]
    public async Task Empty_feeder_job_is_reported()
    {
        var fake = new FakeScanner();
        var client = new EsclScannerClient(fake, NullLogger<EsclScannerClient>.Instance);

        await Assert.ThrowsAsync<DomainException>(() => Collect(client.ScanAsync(Scanner, Settings(ScanSource.Feeder), CancellationToken.None)));
    }

    [Fact]
    public async Task Cancelling_returns_at_once_and_still_closes_the_job()
    {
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

        await foreach (var _ in client.ScanAsync(Scanner, Settings(ScanSource.Feeder), CancellationToken.None))
            break;

        await AssertJobDeleted(fake);
    }
}
