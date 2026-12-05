using System.Globalization;
using System.Xml.Linq;

namespace ScanTalon.Simulator;

/// <summary>The scan job the client asked for, read from its ScanSettings document.</summary>
/// <param name="Source">"Platen" or "Feeder".</param>
/// <param name="ColorMode">"RGB24" or "Grayscale8".</param>
/// <param name="Resolution">Dots per inch.</param>
/// <param name="Width">Width of the scan region in 1/300 inch.</param>
/// <param name="Height">Height of the scan region in 1/300 inch.</param>
/// <param name="Duplex">Both sides in one pass.</param>
public sealed record JobSettings(string Source, string ColorMode, int Resolution, int Width, int Height, bool Duplex);

/// <summary>Writes the simulator's eSCL documents (capabilities, status) and reads the client's ScanSettings.</summary>
internal static class SimulatorXml
{
    /// <summary>The eSCL namespace; a fixed URI from the protocol's origins.</summary>
    private static readonly XNamespace Scan = "http://schemas.hp.com/imaging/escl/2011/05/03";

    /// <summary>The PWG semantic model namespace.</summary>
    private static readonly XNamespace Pwg = "http://www.pwg.org/schemas/2010/12/sm";

    /// <summary>The resolutions the simulator offers; 600 dpi is the most it renders, to keep pages small enough.</summary>
    public static readonly int[] Resolutions = [75, 150, 200, 300, 600];

    /// <summary>Widest and longest area of both sources in 1/300 inch: Letter width by A4 length, as many scanners report.</summary>
    public const int MaxWidth = 2550, MaxHeight = 3508;

    /// <summary>The ScannerCapabilities document for <paramref name="profile"/>.</summary>
    public static string Capabilities(SimulatorProfile profile)
    {
        var shared = profile.SharedProfilesOnly;
        var root = new XElement(Scan + "ScannerCapabilities",
            Namespaces(profile),
            new XElement(Pwg + "Version", profile.Version),
            new XElement(Pwg + "MakeAndModel", profile.MakeAndModel),
            new XElement(Pwg + "SerialNumber", "SIM-0001"),
            shared ? new XElement(Scan + "SettingProfiles", SettingProfile(profile, name: "p1")) : null,
            profile.HasPlaten ? new XElement(Scan + "Platen", Input("PlatenInputCaps", profile)) : null,
            profile.HasFeeder
                ? new XElement(Scan + "Adf",
                    Input("AdfSimplexInputCaps", profile),
                    profile.DuplexFeeder ? Input("AdfDuplexInputCaps", profile) : null,
                    new XElement(Scan + "FeederCapacity", 50))
                : null);
        return Document(root);
    }

    /// <summary>The ScannerStatus document: idle or processing, and the feeder's paper state.</summary>
    public static string Status(SimulatorProfile profile, bool processing, bool feederLoaded) => Document(
        new XElement(Scan + "ScannerStatus",
            Namespaces(profile),
            new XElement(Pwg + "Version", profile.Version),
            new XElement(Pwg + "State", processing ? "Processing" : "Idle"),
            profile.HasFeeder && !profile.NoAdfState
                ? new XElement(Scan + "AdfState", feederLoaded ? "ScannerAdfLoaded" : "ScannerAdfEmpty")
                : null));

    /// <summary>Reads a ScanSettings document by local names, so any namespace prefixes work.</summary>
    /// <returns>The job, or null when the document is not ScanSettings or misses a value.</returns>
    public static JobSettings? ParseSettings(string xml)
    {
        XElement root;
        try
        {
            root = XDocument.Parse(xml).Root!;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
        string? Value(string name) => root.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value;
        int Number(string name) => int.TryParse(Value(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

        if (root.Name.LocalName != "ScanSettings" || Value("InputSource") is not { } source) return null;
        return new JobSettings(source, Value("ColorMode") ?? "RGB24", Number("XResolution"),
            Number("Width") is > 0 and var w ? w : MaxWidth, Number("Height") is > 0 and var h ? h : MaxHeight,
            Value("Duplex") == "true");
    }

    /// <summary>The namespace declarations: the usual prefixes, or others for <see cref="SimulatorProfile.OtherPrefixes"/>.</summary>
    private static object[] Namespaces(SimulatorProfile profile) => profile.OtherPrefixes
        ? [new XAttribute("xmlns", Scan.NamespaceName), new XAttribute(XNamespace.Xmlns + "sm", Pwg)]
        : [new XAttribute(XNamespace.Xmlns + "scan", Scan), new XAttribute(XNamespace.Xmlns + "pwg", Pwg)];

    /// <summary>One <c>*InputCaps</c> element with sizes and setting profiles (or references to shared ones).</summary>
    private static XElement Input(string name, SimulatorProfile profile) => new(Scan + name,
        new XElement(Scan + "MinWidth", 16),
        new XElement(Scan + "MaxWidth", MaxWidth),
        new XElement(Scan + "MinHeight", 16),
        new XElement(Scan + "MaxHeight", MaxHeight),
        new XElement(Scan + "SettingProfiles",
            profile.SharedProfilesOnly ? new XElement(Scan + "SettingProfile", new XAttribute("ref", "p1")) : SettingProfile(profile, name: null)));

    /// <summary>The colour modes, formats and resolutions, as a list or as a range.</summary>
    private static XElement SettingProfile(SimulatorProfile profile, string? name) => new(Scan + "SettingProfile",
        name is null ? null : new XAttribute("name", name),
        new XElement(Scan + "ColorModes",
            new XElement(Scan + "ColorMode", "BlackAndWhite1"),
            new XElement(Scan + "ColorMode", "Grayscale8"),
            new XElement(Scan + "ColorMode", "RGB24")),
        new XElement(Scan + "DocumentFormats",
            new XElement(Pwg + "DocumentFormat", "image/jpeg"),
            new XElement(Scan + "DocumentFormatExt", "image/jpeg")),
        new XElement(Scan + "SupportedResolutions", profile.ResolutionRange
            ? new XElement(Scan + "ResolutionRange", Range("XResolutionRange"), Range("YResolutionRange"))
            : new XElement(Scan + "DiscreteResolutions", Resolutions.Select(dpi => new XElement(Scan + "DiscreteResolution",
                new XElement(Scan + "XResolution", dpi),
                new XElement(Scan + "YResolution", dpi))))));

    /// <summary>A resolution range from the lowest to the highest offered resolution, in steps of 1 dpi.</summary>
    private static XElement Range(string name) => new(Scan + name,
        new XElement(Scan + "Min", Resolutions[0]),
        new XElement(Scan + "Max", Resolutions[^1]),
        new XElement(Scan + "Normal", 300),
        new XElement(Scan + "Step", 1));

    /// <summary>The document as text with an XML declaration.</summary>
    private static string Document(XElement root) => "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + root;
}
