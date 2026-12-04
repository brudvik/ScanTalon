namespace ScanTalon.Domain.Scanning;

/// <summary>A standard paper format the user can pick as the scan area.</summary>
/// <param name="Name">Display name of the format, e.g. <c>A4</c>; not translated, because the names are international.</param>
/// <param name="WidthMm">Width of the sheet in portrait orientation, in millimetres.</param>
/// <param name="HeightMm">Height of the sheet in portrait orientation, in millimetres.</param>
public sealed record PaperSize(string Name, double WidthMm, double HeightMm)
{
    /// <summary>ISO A3, 297 × 420 mm. Larger than the glass of most office scanners; filtered out by <see cref="FitsIn"/>.</summary>
    public static readonly PaperSize A3 = new("A3", 297, 420);

    /// <summary>ISO A4, 210 × 297 mm; the usual format in Norway and the default.</summary>
    public static readonly PaperSize A4 = new("A4", 210, 297);

    /// <summary>ISO A5, 148 × 210 mm.</summary>
    public static readonly PaperSize A5 = new("A5", 148, 210);

    /// <summary>US Letter, 8.5 × 11 inch.</summary>
    public static readonly PaperSize Letter = new("Letter", 215.9, 279.4);

    /// <summary>US Legal, 8.5 × 14 inch. Usually fits only through the feeder, not on the glass.</summary>
    public static readonly PaperSize Legal = new("Legal", 215.9, 355.6);

    /// <summary>All known formats, the default (A4) first so it heads a picker list.</summary>
    public static IReadOnlyList<PaperSize> All { get; } = [A4, A3, A5, Letter, Legal];

    /// <summary>The scan region for this format, placed in the top-left corner of the scan area.</summary>
    /// <returns>The region in eSCL units (1/300 inch).</returns>
    /// <remarks>
    /// The top-left corner is the scanner's origin: on the glass that is the corner the user aligns
    /// the sheet with, and in the feeder the sheet is fed from the same edge.
    /// </remarks>
    public ScanRegion ToRegion() => ScanRegion.FromMillimeters(0, 0, WidthMm, HeightMm);

    /// <summary>Whether a sheet of this format can be scanned by the given input source.</summary>
    /// <param name="input">The capabilities of the glass or the feeder.</param>
    /// <returns>True when the format lies between the source's minimum and maximum size.</returns>
    public bool FitsIn(InputCapabilities input)
    {
        var region = ToRegion();
        // Allow 10 units (under 1 mm) of tolerance: scanners report their sizes rounded down, so an
        // A4 sheet can come out a unit or two larger than a feeder that clearly takes A4.
        return region.Width <= input.MaxWidth + 10 && region.Height <= input.MaxHeight + 10
            && region.Width >= input.MinWidth - 10 && region.Height >= input.MinHeight - 10;
    }

    /// <summary>Returns <see cref="Name"/>, so a combo box can show the record directly.</summary>
    public override string ToString() => Name;
}
