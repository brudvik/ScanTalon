using System.Globalization;
using System.Xml.Linq;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.Infrastructure.Escl;

/// <summary>Reads and writes the XML of the eSCL (Mopria/AirScan) protocol.</summary>
internal static class EsclXml
{
    public static readonly XNamespace Scan = "http://schemas.hp.com/imaging/escl/2011/05/03";
    public static readonly XNamespace Pwg = "http://www.pwg.org/schemas/2010/12/sm";

    public static ScannerCapabilities ParseCapabilities(string xml)
    {
        var root = XDocument.Parse(xml).Root ?? throw new FormatException("Tomt svar fra skanneren.");
        var sharedProfiles = root.Element(Scan + "SettingProfiles");

        var platen = root.Element(Scan + "Platen")?.Element(Scan + "PlatenInputCaps");
        var adf = root.Element(Scan + "Adf");
        var feederSimplex = adf?.Element(Scan + "AdfSimplexInputCaps");
        var feederDuplex = adf?.Element(Scan + "AdfDuplexInputCaps");

        return new ScannerCapabilities(
            MakeAndModel: (string?)root.Element(Pwg + "MakeAndModel") ?? "Ukjent skanner",
            Version: (string?)root.Element(Pwg + "Version") ?? "2.0",
            Platen: platen is null ? null : ParseInput(platen, sharedProfiles, supportsDuplex: false),
            Feeder: feederSimplex is null ? null : ParseInput(feederSimplex, sharedProfiles, supportsDuplex: feederDuplex is not null),
            FeederCapacity: (int?)adf?.Element(Scan + "FeederCapacity") ?? 0);
    }

    private static InputCapabilities ParseInput(XElement input, XElement? sharedProfiles, bool supportsDuplex)
    {
        // Profiles are usually inside the input; some scanners only reference shared ones at the root.
        var profiles = input.Element(Scan + "SettingProfiles")?.Elements(Scan + "SettingProfile").ToList() ?? [];
        if (!profiles.Any(p => p.HasElements) && sharedProfiles is not null)
            profiles = sharedProfiles.Elements(Scan + "SettingProfile").ToList();

        var resolutions = profiles
            .SelectMany(p => p.Descendants(Scan + "DiscreteResolution"))
            .Select(r => ((int?)r.Element(Scan + "XResolution"), (int?)r.Element(Scan + "YResolution")))
            .Where(r => r.Item1 is > 0 && r.Item1 == r.Item2)
            .Select(r => r.Item1!.Value)
            .Distinct()
            .Order()
            .ToList();

        var colorModes = profiles
            .SelectMany(p => p.Descendants(Scan + "ColorMode"))
            .Select(e => e.Value switch
            {
                "RGB24" => ColorMode.Color,
                "Grayscale8" => ColorMode.Grayscale,
                _ => (ColorMode?)null
            })
            .OfType<ColorMode>()
            .Distinct()
            .Order()
            .ToList();

        return new InputCapabilities(
            MinWidth: (int?)input.Element(Scan + "MinWidth") ?? 8,
            MaxWidth: (int?)input.Element(Scan + "MaxWidth") ?? 2550,
            MinHeight: (int?)input.Element(Scan + "MinHeight") ?? 8,
            MaxHeight: (int?)input.Element(Scan + "MaxHeight") ?? 3508,
            Resolutions: resolutions.Count > 0 ? resolutions : [75, 150, 300],
            ColorModes: colorModes.Count > 0 ? colorModes : [ColorMode.Color, ColorMode.Grayscale],
            SupportsDuplex: supportsDuplex);
    }

    public static ScannerStatus ParseStatus(string xml)
    {
        var root = XDocument.Parse(xml).Root ?? throw new FormatException("Tomt svar fra skanneren.");
        var state = (string?)root.Element(Pwg + "State") switch
        {
            "Idle" => ScannerState.Idle,
            "Processing" => ScannerState.Processing,
            "Testing" => ScannerState.Testing,
            "Stopped" => ScannerState.Stopped,
            "Down" => ScannerState.Down,
            _ => ScannerState.Unknown
        };
        var adfState = (string?)root.Element(Scan + "AdfState");
        // When the scanner does not report the feeder state, do not block the user.
        var loaded = adfState is null || adfState == "ScannerAdfLoaded";
        return new ScannerStatus(state, loaded, adfState);
    }

    public static string BuildScanSettings(ScanSettings settings, string version)
    {
        var region = settings.Region;
        var format = "image/jpeg";
        var document = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(Scan + "ScanSettings",
                new XAttribute(XNamespace.Xmlns + "scan", Scan),
                new XAttribute(XNamespace.Xmlns + "pwg", Pwg),
                new XElement(Pwg + "Version", version),
                new XElement(Scan + "Intent", settings.Intent.ToString()),
                new XElement(Pwg + "ScanRegions",
                    new XAttribute(Pwg + "MustHonor", "false"),
                    new XElement(Pwg + "ScanRegion",
                        new XElement(Pwg + "ContentRegionUnits", "escl:ThreeHundredthsOfInches"),
                        new XElement(Pwg + "XOffset", Invariant(region.X)),
                        new XElement(Pwg + "YOffset", Invariant(region.Y)),
                        new XElement(Pwg + "Width", Invariant(region.Width)),
                        new XElement(Pwg + "Height", Invariant(region.Height)))),
                new XElement(Pwg + "DocumentFormat", format),
                new XElement(Scan + "DocumentFormatExt", format),
                new XElement(Pwg + "InputSource", settings.Source == ScanSource.Feeder ? "Feeder" : "Platen"),
                new XElement(Scan + "ColorMode", settings.ColorMode == ColorMode.Color ? "RGB24" : "Grayscale8"),
                new XElement(Scan + "XResolution", Invariant(settings.Resolution)),
                new XElement(Scan + "YResolution", Invariant(settings.Resolution))));

        return document.Declaration + Environment.NewLine + document.Root;
    }

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
