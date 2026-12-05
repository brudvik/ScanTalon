using System.Globalization;
using System.Xml.Linq;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.Infrastructure.Escl;

/// <summary>Reads and writes the XML documents of the eSCL (Mopria/AirScan) protocol.</summary>
/// <remarks>
/// Parsing is lenient on purpose: scanners differ in which optional elements they send, so every missing
/// value falls back to a sensible default instead of failing. Only an empty document is an error.
/// </remarks>
internal static class EsclXml
{
    /// <summary>The eSCL namespace (prefix <c>scan</c>), a fixed URI from the protocol's origins that scanners expect exactly.</summary>
    public static readonly XNamespace Scan = "http://schemas.hp.com/imaging/escl/2011/05/03";

    /// <summary>The PWG semantic model namespace (prefix <c>pwg</c>), used for the shared elements such as Version and ScanRegions.</summary>
    public static readonly XNamespace Pwg = "http://www.pwg.org/schemas/2010/12/sm";

    /// <summary>Parses the answer to <c>GET ScannerCapabilities</c>.</summary>
    /// <param name="xml">The ScannerCapabilities document.</param>
    /// <returns>
    /// The scanner's model, eSCL version, and the capabilities of its platen and feeder (null for a source
    /// the scanner does not have). Duplex is supported when the feeder lists <c>AdfDuplexInputCaps</c>.
    /// </returns>
    /// <exception cref="FormatException">The document has no root element.</exception>
    /// <exception cref="System.Xml.XmlException">The text is not well-formed XML.</exception>
    public static ScannerCapabilities ParseCapabilities(string xml)
    {
        var root = XDocument.Parse(xml).Root ?? throw new FormatException("The scanner sent an empty response.");
        var sharedProfiles = root.Element(Scan + "SettingProfiles");

        var platen = root.Element(Scan + "Platen")?.Element(Scan + "PlatenInputCaps");
        var adf = root.Element(Scan + "Adf");
        // A duplex-only feeder (no simplex caps) is rare, but its duplex caps then describe the feeder.
        var feederSimplex = adf?.Element(Scan + "AdfSimplexInputCaps") ?? adf?.Element(Scan + "AdfDuplexInputCaps");
        var feederDuplex = adf?.Element(Scan + "AdfDuplexInputCaps");

        return new ScannerCapabilities(
            MakeAndModel: (string?)root.Element(Pwg + "MakeAndModel") ?? "", // Empty: the app then keeps the name it already has (from discovery).
            // eSCL 2.0 is what practically all scanners speak; it is echoed back in ScanSettings.
            Version: (string?)root.Element(Pwg + "Version") ?? "2.0",
            Platen: platen is null ? null : ParseInput(platen, sharedProfiles, supportsDuplex: false),
            Feeder: feederSimplex is null ? null : ParseInput(feederSimplex, sharedProfiles, supportsDuplex: feederDuplex is not null),
            FeederCapacity: (int?)adf?.Element(Scan + "FeederCapacity") ?? 0);
    }

    /// <summary>Parses one <c>*InputCaps</c> element (platen or feeder) into sizes, resolutions and colour modes.</summary>
    /// <param name="input">The PlatenInputCaps or AdfSimplexInputCaps element.</param>
    /// <param name="sharedProfiles">The root-level SettingProfiles, used when the input only references profiles.</param>
    /// <param name="supportsDuplex">Whether this source can scan both sides.</param>
    /// <remarks>
    /// Sizes are in eSCL units (1/300 inch). The defaults when an element is missing are a US Letter width by
    /// A4 height (2550 × 3508) and the resolutions and colour modes every eSCL scanner must support.
    /// </remarks>
    private static InputCapabilities ParseInput(XElement input, XElement? sharedProfiles, bool supportsDuplex)
    {
        // Profiles are usually inside the input; some scanners only reference shared ones at the root
        // (empty SettingProfile elements with a ref attribute), so fall back to those.
        var profiles = input.Element(Scan + "SettingProfiles")?.Elements(Scan + "SettingProfile").ToList() ?? [];
        if (!profiles.Any(p => p.HasElements) && sharedProfiles is not null)
            profiles = sharedProfiles.Elements(Scan + "SettingProfile").ToList();

        // Only square resolutions (X == Y): the app offers one dpi value and sends it for both axes.
        var resolutions = profiles
            .SelectMany(p => p.Descendants(Scan + "DiscreteResolution"))
            .Select(r => ((int?)r.Element(Scan + "XResolution"), (int?)r.Element(Scan + "YResolution")))
            .Where(r => r.Item1 is > 0 && r.Item1 == r.Item2)
            .Select(r => r.Item1!.Value)
            .Concat(profiles.SelectMany(p => p.Descendants(Scan + "ResolutionRange")).SelectMany(FromRange))
            .Distinct()
            .Order()
            .ToList();

        // Only the modes the app supports; others (e.g. BlackAndWhite1) are skipped.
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

    /// <summary>The usual resolutions, offered from a <c>ResolutionRange</c> when they lie in it.</summary>
    private static readonly int[] CommonResolutions = [75, 100, 150, 200, 300, 400, 600, 1200];

    /// <summary>
    /// The common resolutions inside a <c>ResolutionRange</c> (Min, Max, Step, for X and Y), which some
    /// scanners report instead of a list of discrete resolutions.
    /// </summary>
    /// <remarks>
    /// A value must lie within both the X and the Y range and on the range's steps counted from Min, since
    /// the app sends the same value for both axes. The range's Normal value is included as well, so a
    /// scanner with an unusual range still offers its preferred resolution.
    /// </remarks>
    private static IEnumerable<int> FromRange(XElement range)
    {
        var x = range.Element(Scan + "XResolutionRange");
        var y = range.Element(Scan + "YResolutionRange") ?? x;
        if (x is null || y is null) return [];

        bool Fits(XElement axis, int dpi)
        {
            var min = (int?)axis.Element(Scan + "Min") ?? 0;
            var max = (int?)axis.Element(Scan + "Max") ?? 0;
            var step = Math.Max(1, (int?)axis.Element(Scan + "Step") ?? 1);
            return dpi >= min && dpi <= max && (dpi - min) % step == 0;
        }

        var normal = (int?)x.Element(Scan + "Normal");
        return CommonResolutions.Append(normal ?? 0).Where(dpi => dpi > 0 && Fits(x, dpi) && Fits(y, dpi));
    }

    /// <summary>Parses the answer to <c>GET ScannerStatus</c>.</summary>
    /// <param name="xml">The ScannerStatus document.</param>
    /// <returns>The scanner state, whether the feeder has paper, and the raw feeder state for diagnostics.</returns>
    /// <exception cref="FormatException">The document has no root element.</exception>
    /// <exception cref="System.Xml.XmlException">The text is not well-formed XML.</exception>
    public static ScannerStatus ParseStatus(string xml)
    {
        var root = XDocument.Parse(xml).Root ?? throw new FormatException("The scanner sent an empty response.");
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
        // When the scanner does not report the feeder state, assume paper is there rather than block the user;
        // the scan itself reports an empty feeder (no pages) if it is not.
        var loaded = adfState is null || adfState == "ScannerAdfLoaded";
        return new ScannerStatus(state, loaded, adfState);
    }

    /// <summary>Builds the ScanSettings document that is POSTed to <c>ScanJobs</c>.</summary>
    /// <param name="settings">Source, colour mode, resolution, intent and region (in 1/300 inch).</param>
    /// <param name="version">The eSCL version the scanner reported in its capabilities.</param>
    /// <returns>The XML text, with an XML declaration.</returns>
    /// <remarks>
    /// The element order follows the eSCL schema (Version, Intent, ScanRegions, DocumentFormat, InputSource,
    /// ColorMode, resolutions). Some scanners parse the document strictly in that order and reject or ignore
    /// elements out of place, so do not reorder them. The region is marked <c>MustHonor="false"</c> so a
    /// scanner may adjust it slightly instead of refusing the job. JPEG is requested in both the PWG and the
    /// eSCL format elements because scanners read one or the other.
    /// <c>Duplex</c> comes last and only for a two-sided feeder scan, so a single-sided job is exactly
    /// what scanners have always been sent; scanners that know the element read it after the resolutions.
    /// </remarks>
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
                new XElement(Scan + "YResolution", Invariant(settings.Resolution)),
                settings.Duplex ? new XElement(Scan + "Duplex", "true") : null));

        // XDocument.ToString() drops the declaration, so it is written out separately.
        return document.Declaration + Environment.NewLine + document.Root;
    }

    /// <summary>Formats a number for XML: never with the user's culture (no thousands separators).</summary>
    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
