namespace ScanTalon.Domain.Scanning;

/// <summary>Capabilities of one input source (platen or feeder). Sizes are in 1/300 inch.</summary>
public sealed record InputCapabilities(
    int MinWidth,
    int MaxWidth,
    int MinHeight,
    int MaxHeight,
    IReadOnlyList<int> Resolutions,
    IReadOnlyList<ColorMode> ColorModes,
    bool SupportsDuplex)
{
    public ScanRegion FullArea => new(0, 0, MaxWidth, MaxHeight);
}

public sealed record ScannerCapabilities(
    string MakeAndModel,
    string Version,
    InputCapabilities? Platen,
    InputCapabilities? Feeder,
    int FeederCapacity)
{
    public InputCapabilities? For(ScanSource source) => source switch
    {
        ScanSource.Platen => Platen,
        ScanSource.Feeder => Feeder,
        _ => null
    };
}

public enum ScannerState
{
    Idle,
    Processing,
    Testing,
    Stopped,
    Down,
    Unknown
}

public sealed record ScannerStatus(ScannerState State, bool FeederLoaded, string? FeederState);

public sealed record ScannerInfo(string Name, Uri BaseUri)
{
    public override string ToString() => $"{Name} ({BaseUri.Host})";
}
