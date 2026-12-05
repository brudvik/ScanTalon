using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Simulator;

/// <summary>
/// A pretend eSCL scanner served over real HTTP (Kestrel), with the resources a real scanner has:
/// <c>ScannerCapabilities</c>, <c>ScannerStatus</c>, <c>ScanJobs</c>, <c>NextDocument</c> and DELETE.
/// </summary>
/// <remarks>
/// Used by the console program (to try the app without a scanner) and by the tests, which start it on
/// a free port and run the app's own eSCL client against it.
/// </remarks>
public sealed class EsclSimulator : IAsyncDisposable
{
    private readonly WebApplication _app;

    private EsclSimulator(WebApplication app, SimulatorState state, Uri baseUri)
    {
        _app = app;
        State = state;
        BaseUri = baseUri;
    }

    /// <summary>The scanner's eSCL root, e.g. <c>http://127.0.0.1:8090/eSCL/</c>.</summary>
    public Uri BaseUri { get; }

    /// <summary>The jobs, pages and requests so far.</summary>
    public SimulatorState State { get; }

    /// <summary>Starts the simulator.</summary>
    /// <param name="profile">How the scanner behaves.</param>
    /// <param name="port">The TCP port; 0 picks a free one.</param>
    /// <param name="anyAddress">Listen on every network address (so other computers can reach it), not only on this computer.</param>
    /// <param name="log">Write every request to the console.</param>
    /// <returns>The running simulator.</returns>
    public static async Task<EsclSimulator> StartAsync(SimulatorProfile profile, int port = 0, bool anyAddress = false, bool log = false)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://{(anyAddress ? "0.0.0.0" : "127.0.0.1")}:{port}");
        var app = builder.Build();
        var state = new SimulatorState(profile);

        app.Use(async (context, next) =>
        {
            await next();
            var line = $"{context.Request.Method} {context.Request.Path} {context.Response.StatusCode}";
            state.Log.Enqueue(line);
            if (log) Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {line}");
        });
        Map(app, state, profile);

        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        var bound = new Uri(address.Replace("0.0.0.0", "127.0.0.1"));
        return new EsclSimulator(app, state, new Uri(bound, "/eSCL/"));
    }

    /// <summary>The eSCL resources.</summary>
    private static void Map(WebApplication app, SimulatorState state, SimulatorProfile profile)
    {
        app.MapGet("/eSCL/ScannerCapabilities", () => Xml(SimulatorXml.Capabilities(profile)));
        app.MapGet("/eSCL/ScannerStatus", () => Xml(SimulatorXml.Status(profile, state.IsProcessing, state.FeederLoaded)));

        app.MapPost("/eSCL/ScanJobs", async (HttpContext context) =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var settings = SimulatorXml.ParseSettings(await reader.ReadToEndAsync());
            var root = new Uri($"{context.Request.Scheme}://{context.Request.Host}/eSCL/");
            var answer = state.CreateJob(settings, root);
            if (answer.Location is not null) context.Response.Headers.Location = answer.Location;
            return Results.StatusCode(answer.Status);
        });

        app.MapGet("/eSCL/ScanJobs/{id:int}/NextDocument", (int id) =>
        {
            var answer = state.NextDocument(id);
            return answer.Body is null
                ? Results.StatusCode(answer.Status)
                : Results.File(answer.Body, profile.OctetStreamPages ? "application/octet-stream" : "image/jpeg");
        });

        app.MapDelete("/eSCL/ScanJobs/{id:int}", (int id) => Results.StatusCode(state.Delete(id).Status));
    }

    /// <summary>An XML answer with the content type scanners use.</summary>
    private static IResult Xml(string xml) => Results.Text(xml, "text/xml");

    /// <summary>Stops the web server.</summary>
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
