using ScanTalon.Simulator;

// The console program: starts a simulated scanner so the app can be tried without hardware.
//
//   dotnet run --project tools/ScanTalon.Simulator -- --profile duplex --port 8090
//
// Then, in ScanTalon: "Add by address" → 127.0.0.1:8090. Every request is written to the console.

var profileName = "basic";
var port = 8090;
var anyAddress = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--profile" when i + 1 < args.Length:
            profileName = args[++i];
            break;
        case "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var p):
            port = p;
            i++;
            break;
        case "--any-address":
            anyAddress = true;
            break;
        case "--list":
        case "--help":
            PrintProfiles();
            return 0;
    }
}

if (SimulatorProfile.Find(profileName) is not { } profile)
{
    Console.Error.WriteLine($"Unknown profile '{profileName}'.");
    PrintProfiles();
    return 1;
}

await using var simulator = await EsclSimulator.StartAsync(profile, port, anyAddress, log: true);
Console.WriteLine($"ScanTalon Simulator: profile '{profile.Name}' – {profile.Description}");
Console.WriteLine($"eSCL address: {simulator.BaseUri}");
Console.WriteLine($"In ScanTalon, use \"Add by address\" with {simulator.BaseUri.Host}:{simulator.BaseUri.Port}. Press Ctrl+C to stop.");

var stop = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.TrySetResult();
};
await stop.Task;
return 0;

static void PrintProfiles()
{
    Console.WriteLine("Usage: ScanTalon.Simulator [--profile <name>] [--port <port>] [--any-address]");
    Console.WriteLine("Profiles:");
    foreach (var p in SimulatorProfile.All) Console.WriteLine($"  {p.Name,-12} {p.Description}");
}
