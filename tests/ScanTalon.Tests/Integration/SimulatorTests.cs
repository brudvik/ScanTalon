using ScanTalon.Application.Scanning;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;
using ScanTalon.Simulator;
using Microsoft.Extensions.Logging.Abstractions;

namespace ScanTalon.Tests.Integration;

/// <summary>
/// Runs the app's real eSCL client over real HTTP against the simulated scanner, once per behaviour
/// that real scanners show: two-sided feeders, slow pages, a busy scanner after a job, relative job
/// addresses, 410 at the end of a job, glass jobs that never end, resolution ranges, paper jams and an
/// empty feeder.
/// </summary>
public class SimulatorTests
{
    /// <summary>Creates a plain <see cref="HttpClient"/> per call, as the app's factory would.</summary>
    private sealed class Factory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromSeconds(30) };
    }

    private static EsclScannerClient Client() => new(new Factory(), NullLogger<EsclScannerClient>.Instance);

    private static ScanSettings Settings(ScanSource source, bool duplex = false, int dpi = 75) =>
        new(source, ColorMode.Color, dpi, ScanIntent.Document, PaperSize.A4.ToRegion(), duplex);

    private static async Task<List<byte[]>> ScanAll(EsclScannerClient client, Uri scanner, ScanSettings settings)
    {
        var pages = new List<byte[]>();
        await foreach (var page in client.ScanAsync(scanner, settings, CancellationToken.None)) pages.Add(page);
        return pages;
    }

    [Theory]
    [InlineData("basic", true, true, false)]
    [InlineData("duplex", true, true, true)]
    [InlineData("feeder-only", false, true, true)]
    [InlineData("platen-only", true, false, false)]
    [InlineData("quirky", true, true, false)]
    public async Task Capabilities_are_read_for_every_kind_of_scanner(string profile, bool platen, bool feeder, bool duplex)
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find(profile)!);

        var caps = await Client().GetCapabilitiesAsync(sim.BaseUri, CancellationToken.None);

        Assert.Equal("ScanTalon Simulator", caps.MakeAndModel);
        Assert.Equal(platen, caps.Platen is not null);
        Assert.Equal(feeder, caps.Feeder is not null);
        Assert.Equal(duplex, caps.Feeder?.SupportsDuplex == true);
        var input = caps.Platen ?? caps.Feeder!;
        Assert.Contains(300, input.Resolutions);
        Assert.Equal([ColorMode.Color, ColorMode.Grayscale], input.ColorModes);
    }

    [Fact]
    public async Task A_resolution_range_offers_the_usual_steps_inside_it()
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find("quirky")!);

        var caps = await Client().GetCapabilitiesAsync(sim.BaseUri, CancellationToken.None);

        Assert.Equal([75, 100, 150, 200, 300, 400, 600], caps.Platen!.Resolutions);
    }

    [Fact]
    public async Task Glass_and_feeder_deliver_their_pages_as_jpegs()
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find("basic")!);
        var client = Client();

        var glass = await ScanAll(client, sim.BaseUri, Settings(ScanSource.Platen));
        var feeder = await ScanAll(client, sim.BaseUri, Settings(ScanSource.Feeder));

        Assert.Single(glass);
        Assert.Equal(3, feeder.Count);
        Assert.All(glass.Concat(feeder), page => Assert.Equal([0xFF, 0xD8], page[..2]));
    }

    [Fact]
    public async Task A_two_sided_feeder_delivers_both_sides_in_one_job()
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find("duplex")!);

        var pages = await ScanAll(Client(), sim.BaseUri, Settings(ScanSource.Feeder, duplex: true));

        Assert.Equal(6, pages.Count);
        Assert.True(Assert.Single(sim.State.Jobs).Duplex);
    }

    [Fact]
    public async Task A_one_sided_feeder_is_never_asked_for_both_sides()
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find("basic")!);

        var error = await Assert.ThrowsAsync<DomainException>(() => ScanAll(Client(), sim.BaseUri, Settings(ScanSource.Feeder, duplex: true)));

        Assert.Equal(ErrorCode.DuplexNotSupported, error.Code);
        Assert.Empty(sim.State.Jobs);
    }

    [Fact]
    public async Task Quirky_job_addresses_and_endings_are_handled()
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find("quirky")!);
        var client = Client();

        // The glass job never says it is done; the client stops after its one page anyway.
        var glass = await ScanAll(client, sim.BaseUri, Settings(ScanSource.Platen)).WaitAsync(TimeSpan.FromSeconds(20));
        // Relative Location with a trailing slash, 410 at the end, pages as octet-stream.
        await WaitUntilIdle(sim);
        var feeder = await ScanAll(client, sim.BaseUri, Settings(ScanSource.Feeder));

        Assert.Single(glass);
        Assert.Equal(3, feeder.Count);
        Assert.Contains(sim.State.Log, line => line.EndsWith("/NextDocument 410"));
    }

    [Fact]
    public async Task Slow_pages_and_a_busy_scanner_after_a_job_are_waited_for()
    {
        var profile = SimulatorProfile.Find("slow")! with { FeederSheets = 2, NotReadyPolls = 2, BusyAfterJobPolls = 2 };
        await using var sim = await EsclSimulator.StartAsync(profile);
        var client = Client();

        var first = await ScanAll(client, sim.BaseUri, Settings(ScanSource.Feeder));
        var second = await ScanAll(client, sim.BaseUri, Settings(ScanSource.Feeder));

        Assert.Equal(2, first.Count);
        Assert.Equal(2, second.Count);
        Assert.Contains(sim.State.Log, line => line == "POST /eSCL/ScanJobs 503");
        Assert.Contains(sim.State.Log, line => line.EndsWith("/NextDocument 503"));
    }

    [Fact]
    public async Task A_paper_jam_stops_the_scan_with_a_clear_error()
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find("jam")!);
        var pages = new List<byte[]>();

        var error = await Assert.ThrowsAsync<DomainException>(async () =>
        {
            await foreach (var page in Client().ScanAsync(sim.BaseUri, Settings(ScanSource.Feeder), CancellationToken.None)) pages.Add(page);
        });

        Assert.Equal(ErrorCode.ScannerStopped, error.Code);
        Assert.Equal(2, pages.Count);
    }

    [Fact]
    public async Task An_empty_feeder_is_reported_before_scanning()
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find("empty")!);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            Client().EnsureReadyAsync(sim.BaseUri, ScanSource.Feeder, CancellationToken.None));

        Assert.Equal(ErrorCode.FeederEmpty, error.Code);
    }

    [Fact]
    public async Task A_resolution_the_scanner_does_not_list_is_refused()
    {
        await using var sim = await EsclSimulator.StartAsync(SimulatorProfile.Find("basic")!);

        var error = await Assert.ThrowsAsync<DomainException>(() => ScanAll(Client(), sim.BaseUri, Settings(ScanSource.Platen, dpi: 123)));

        Assert.Equal(ErrorCode.SettingsRejected, error.Code);
    }

    /// <summary>Waits for the background DELETE that ends a glass job, as the app's readiness check does.</summary>
    private static async Task WaitUntilIdle(EsclSimulator sim)
    {
        for (var i = 0; i < 100 && sim.State.IsProcessing; i++) await Task.Delay(50);
    }
}
