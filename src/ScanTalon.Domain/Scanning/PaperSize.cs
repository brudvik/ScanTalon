namespace ScanTalon.Domain.Scanning;

public sealed record PaperSize(string Name, double WidthMm, double HeightMm)
{
    public static readonly PaperSize A3 = new("A3", 297, 420);
    public static readonly PaperSize A4 = new("A4", 210, 297);
    public static readonly PaperSize A5 = new("A5", 148, 210);
    public static readonly PaperSize Letter = new("Letter", 215.9, 279.4);
    public static readonly PaperSize Legal = new("Legal", 215.9, 355.6);

    public static IReadOnlyList<PaperSize> All { get; } = [A4, A3, A5, Letter, Legal];

    public ScanRegion ToRegion() => ScanRegion.FromMillimeters(0, 0, WidthMm, HeightMm);

    public bool FitsIn(InputCapabilities input)
    {
        var region = ToRegion();
        // Allow a few units of tolerance; scanners report max sizes rounded down.
        return region.Width <= input.MaxWidth + 10 && region.Height <= input.MaxHeight + 10
            && region.Width >= input.MinWidth - 10 && region.Height >= input.MinHeight - 10;
    }

    public override string ToString() => Name;
}
