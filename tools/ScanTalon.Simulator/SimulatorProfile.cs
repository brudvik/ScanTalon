namespace ScanTalon.Simulator;

/// <summary>
/// What the simulated scanner has and how it behaves. Each flag reproduces a behaviour that real eSCL
/// scanners show, named after the behaviour rather than after any make, so the client can be tested
/// against all of them without the hardware.
/// </summary>
/// <param name="Name">The profile's name on the command line, e.g. <c>duplex</c>.</param>
/// <param name="Description">One line for <c>--list</c>.</param>
public sealed record SimulatorProfile(string Name, string Description)
{
    /// <summary>The name the scanner reports (<c>pwg:MakeAndModel</c>).</summary>
    public string MakeAndModel { get; init; } = "ScanTalon Simulator";

    /// <summary>The eSCL version reported; echoed back by the client in its ScanSettings.</summary>
    public string Version { get; init; } = "2.6";

    /// <summary>Whether the scanner has a flatbed glass.</summary>
    public bool HasPlaten { get; init; } = true;

    /// <summary>Whether the scanner has a document feeder.</summary>
    public bool HasFeeder { get; init; } = true;

    /// <summary>Whether the feeder scans both sides in one pass (reports <c>AdfDuplexInputCaps</c>).</summary>
    public bool DuplexFeeder { get; init; }

    /// <summary>Sheets in the feeder for every feeder job; 0 is an empty feeder.</summary>
    public int FeederSheets { get; init; } = 3;

    /// <summary>The job's <c>Location</c> header is a path (<c>/eSCL/ScanJobs/7</c>) instead of an absolute URI.</summary>
    public bool RelativeLocation { get; init; }

    /// <summary>The job's <c>Location</c> ends with a slash (<c>…/ScanJobs/7/</c>).</summary>
    public bool LocationTrailingSlash { get; init; }

    /// <summary>A glass job stays "Processing" after its page and answers 503 forever instead of 404.</summary>
    public bool PlatenJobNeverEnds { get; init; }

    /// <summary>The end of a job is reported with 410 Gone instead of 404 Not Found.</summary>
    public bool GoneAtEnd { get; init; }

    /// <summary>How many times NextDocument answers 503 (not ready yet) before each page.</summary>
    public int NotReadyPolls { get; init; }

    /// <summary>How many times a new job is refused with 503 right after the previous job ended.</summary>
    public int BusyAfterJobPolls { get; init; }

    /// <summary>Resolutions are reported as a range (<c>ResolutionRange</c>) instead of a list.</summary>
    public bool ResolutionRange { get; init; }

    /// <summary>The input sources only reference setting profiles kept at the root of the capabilities.</summary>
    public bool SharedProfilesOnly { get; init; }

    /// <summary>The XML uses other namespace prefixes than the usual <c>scan:</c> and <c>pwg:</c>.</summary>
    public bool OtherPrefixes { get; init; }

    /// <summary>The status leaves out <c>AdfState</c>, so whether the feeder has paper is unknown.</summary>
    public bool NoAdfState { get; init; }

    /// <summary>A job asking for a resolution, colour mode or source the scanner does not list is refused with 400.</summary>
    public bool StrictSettings { get; init; } = true;

    /// <summary>After this many pages the feeder "jams": NextDocument answers 409. 0 never jams.</summary>
    public int JamAfterPage { get; init; }

    /// <summary>The glass holds three photos, two of them slightly turned, instead of a document page.</summary>
    public bool Photos { get; init; }

    /// <summary>Pages are sent as <c>application/octet-stream</c> instead of <c>image/jpeg</c>.</summary>
    public bool OctetStreamPages { get; init; }

    /// <summary>The ready-made profiles, by name.</summary>
    public static IReadOnlyList<SimulatorProfile> All { get; } =
    [
        new("basic", "Glass and a one-sided feeder with 3 sheets; well-behaved."),
        new("duplex", "Glass and a feeder that scans both sides in one pass (3 sheets = 6 pages).") { DuplexFeeder = true },
        new("feeder-only", "Two-sided feeder, no glass.") { HasPlaten = false, DuplexFeeder = true, FeederSheets = 4 },
        new("platen-only", "Glass only, no feeder.") { HasFeeder = false },
        new("slow", "Pages take a while (503 before every page) and the scanner is busy right after a job.")
            { NotReadyPolls = 4, BusyAfterJobPolls = 3 },
        new("quirky", "Relative job location with a trailing slash, 410 at the end, glass job that never ends, " +
                      "resolution range, shared profiles, other XML prefixes, no feeder state, octet-stream pages.")
        {
            RelativeLocation = true, LocationTrailingSlash = true, GoneAtEnd = true, PlatenJobNeverEnds = true,
            ResolutionRange = true, SharedProfilesOnly = true, OtherPrefixes = true, NoAdfState = true,
            OctetStreamPages = true, Version = "2.0"
        },
        new("jam", "The feeder jams after the second page.") { FeederSheets = 5, JamAfterPage = 2 },
        new("empty", "The feeder is empty.") { FeederSheets = 0 },
        new("photos", "Three photos on the glass, two of them turned a little.") { Photos = true },
    ];

    /// <summary>Finds a ready-made profile by name, ignoring case.</summary>
    /// <param name="name">The profile's name.</param>
    /// <returns>The profile, or null when there is none by that name.</returns>
    public static SimulatorProfile? Find(string name) =>
        All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
}
