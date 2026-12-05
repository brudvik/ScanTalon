namespace ScanTalon.Domain.Scanning;

/// <summary>Capabilities of one input source (platen or feeder). Sizes are in 1/300 inch.</summary>
/// <param name="MinWidth">Narrowest scan area the source accepts.</param>
/// <param name="MaxWidth">Widest scan area the source accepts.</param>
/// <param name="MinHeight">Shortest scan area the source accepts.</param>
/// <param name="MaxHeight">Longest scan area the source accepts.</param>
/// <param name="Resolutions">Supported resolutions in dots per inch.</param>
/// <param name="ColorModes">Supported colour modes.</param>
/// <param name="SupportsDuplex">
/// True when the source can scan both sides in one pass (eSCL <c>AdfDuplexInputCaps</c>); the app then
/// scans two-sided in a single job. False for many feeders, which are scanned two-sided in two passes
/// instead (fronts, then the turned stack).
/// </param>
public sealed record InputCapabilities(
    int MinWidth,
    int MaxWidth,
    int MinHeight,
    int MaxHeight,
    IReadOnlyList<int> Resolutions,
    IReadOnlyList<ColorMode> ColorModes,
    bool SupportsDuplex)
{
    /// <summary>The largest area the source can scan, from the origin.</summary>
    public ScanRegion FullArea => new(0, 0, MaxWidth, MaxHeight);
}

/// <summary>What a scanner can do, as reported by <c>GET /eSCL/ScannerCapabilities</c>.</summary>
/// <param name="MakeAndModel">Manufacturer and model, e.g. <c>Example MFP 1000 Series</c>; empty when the scanner does not say.</param>
/// <param name="Version">The eSCL protocol version the scanner speaks, e.g. <c>2.0</c>; echoed in the scan settings of a job.</param>
/// <param name="Platen">The flatbed glass; null when the scanner has none.</param>
/// <param name="Feeder">The automatic document feeder; null when the scanner has none.</param>
/// <param name="FeederCapacity">Sheets the feeder holds; 0 when unknown or when there is no feeder.</param>
public sealed record ScannerCapabilities(
    string MakeAndModel,
    string Version,
    InputCapabilities? Platen,
    InputCapabilities? Feeder,
    int FeederCapacity)
{
    /// <summary>The capabilities of the given source.</summary>
    /// <param name="source">Glass or feeder.</param>
    /// <returns>The source's capabilities, or null when the scanner does not have it.</returns>
    public InputCapabilities? For(ScanSource source) => source switch
    {
        ScanSource.Platen => Platen,
        ScanSource.Feeder => Feeder,
        _ => null
    };
}

/// <summary>The scanner's state as reported by <c>GET /eSCL/ScannerStatus</c> (<c>pwg:State</c>).</summary>
public enum ScannerState
{
    /// <summary>Ready for a new job.</summary>
    Idle,

    /// <summary>
    /// Busy with a job. Some scanners also report this for a few seconds after a job has finished, and keep
    /// a platen job here after its single page, so the application waits a little before giving up.
    /// </summary>
    Processing,

    /// <summary>Running a self test or calibration.</summary>
    Testing,

    /// <summary>Stopped, e.g. by a paper jam or an open cover; the user must act on the scanner.</summary>
    Stopped,

    /// <summary>Out of service.</summary>
    Down,

    /// <summary>The scanner reported a state this application does not know.</summary>
    Unknown
}

/// <summary>A snapshot of the scanner's status.</summary>
/// <param name="State">The overall state.</param>
/// <param name="FeederLoaded">
/// True when the feeder reports paper (eSCL <c>AdfState</c> <c>ScannerAdfLoaded</c>). Also true when the
/// scanner does not report a feeder state at all, so an unknown state never blocks the user.
/// </param>
/// <param name="FeederState">The raw <c>AdfState</c> value, for logging and diagnostics; null when the scanner does not report one.</param>
public sealed record ScannerStatus(ScannerState State, bool FeederLoaded, string? FeederState);

/// <summary>A scanner found on the network or entered by the user.</summary>
/// <param name="Name">Human-readable name, e.g. the <c>ty</c> (model) entry of the mDNS service record.</param>
/// <param name="BaseUri">
/// The scanner's address: the eSCL root of a network scanner, e.g. <c>http://192.168.1.20/eSCL/</c>
/// (request paths are relative to it), or a <c>wia://</c> address for a scanner installed in Windows.
/// </param>
public sealed record ScannerInfo(string Name, Uri BaseUri)
{
    /// <summary>
    /// The name with the host for a network scanner, so two scanners of the same model can be told apart
    /// in a list; just the name for a scanner installed in Windows, whose address has no meaningful host.
    /// </summary>
    public override string ToString() => BaseUri.Scheme is "http" or "https" ? $"{Name} ({BaseUri.Host})" : Name;
}
