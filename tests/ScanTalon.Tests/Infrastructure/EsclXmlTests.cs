using System.Xml.Linq;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Covers the eSCL XML layer (<see cref="EsclXml"/>) and address parsing (<see cref="ScannerAddress"/>):
/// parsing real capabilities and status documents, building ScanSettings in the element order strict
/// scanners require, and turning typed addresses into eSCL base URIs.
/// </summary>
/// <remarks>
/// The capabilities fixture is a recording of a real scanner, so these tests catch parsing
/// regressions against the scanner the app is built for.
/// </remarks>
public class EsclXmlTests
{
    /// <summary>Reads a fixture file copied to the test output folder.</summary>
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public void Parses_recorded_scanner_capabilities()
    {
        var caps = EsclXml.ParseCapabilities(Fixture("sample-scanner-capabilities.xml"));

        Assert.Equal("Example MFP 1000 Series", caps.MakeAndModel);
        Assert.Equal("2.9", caps.Version);

        Assert.NotNull(caps.Platen);
        Assert.Equal(2550, caps.Platen.MaxWidth);
        Assert.Equal(4200, caps.Platen.MaxHeight);
        Assert.Equal([75, 150, 200, 300, 400, 600, 1200], caps.Platen.Resolutions);
        Assert.Equal([ColorMode.Color, ColorMode.Grayscale], caps.Platen.ColorModes);

        // The feeder offers fewer resolutions than the glass, and this feeder is simplex only.
        Assert.NotNull(caps.Feeder);
        Assert.Equal([75, 150, 200, 300], caps.Feeder.Resolutions);
        Assert.False(caps.Feeder.SupportsDuplex);
        Assert.Equal(35, caps.FeederCapacity);
    }

    [Fact]
    public void Paper_sizes_that_fit_this_scanner()
    {
        var caps = EsclXml.ParseCapabilities(Fixture("sample-scanner-capabilities.xml"));

        Assert.True(PaperSize.A4.FitsIn(caps.Platen!));
        Assert.True(PaperSize.A4.FitsIn(caps.Feeder!));
        Assert.False(PaperSize.A3.FitsIn(caps.Platen!));
    }

    [Theory]
    [InlineData("ScannerAdfLoaded", true)]
    [InlineData("ScannerAdfEmpty", false)]
    [InlineData(null, true)] // no AdfState reported: assume loaded rather than block the user
    public void Parses_status(string? adfState, bool loaded)
    {
        var adf = adfState is null ? "" : $"<scan:AdfState>{adfState}</scan:AdfState>";
        var xml = $"""
            <?xml version="1.0"?>
            <scan:ScannerStatus xmlns:pwg="http://www.pwg.org/schemas/2010/12/sm" xmlns:scan="http://schemas.hp.com/imaging/escl/2011/05/03">
              <pwg:Version>2.9</pwg:Version>
              <pwg:State>Idle</pwg:State>
              {adf}
            </scan:ScannerStatus>
            """;

        var status = EsclXml.ParseStatus(xml);

        Assert.Equal(ScannerState.Idle, status.State);
        Assert.Equal(loaded, status.FeederLoaded);
    }

    [Fact]
    public void Builds_scan_settings_in_the_order_scanners_expect()
    {
        var settings = new ScanSettings(ScanSource.Feeder, ColorMode.Grayscale, 300, ScanIntent.Document, PaperSize.A4.ToRegion());

        var xml = EsclXml.BuildScanSettings(settings, "2.9");
        var root = XDocument.Parse(xml).Root!;

        // Some scanners read ScanSettings strictly in schema order, so the order itself is the contract.
        Assert.Equal(
            ["Version", "Intent", "ScanRegions", "DocumentFormat", "DocumentFormatExt", "InputSource", "ColorMode", "XResolution", "YResolution"],
            root.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("Feeder", root.Element(EsclXml.Pwg + "InputSource")!.Value);
        Assert.Equal("Grayscale8", root.Element(EsclXml.Scan + "ColorMode")!.Value);
        // A4 in 1/300 inch: 210 mm x 297 mm = 2480 x 3508.
        var region = root.Descendants(EsclXml.Pwg + "ScanRegion").Single();
        Assert.Equal("2480", region.Element(EsclXml.Pwg + "Width")!.Value);
        Assert.Equal("3508", region.Element(EsclXml.Pwg + "Height")!.Value);
    }

    [Theory]
    [InlineData("192.168.1.119", "http://192.168.1.119/eSCL/")]
    [InlineData(" 192.168.1.119 ", "http://192.168.1.119/eSCL/")]
    [InlineData("http://192.168.1.119:8080", "http://192.168.1.119:8080/eSCL/")]
    [InlineData("https://printer.local/eSCL", "https://printer.local/eSCL/")]
    [InlineData("http://host/custom/path/", "http://host/custom/path/")]
    public void Parses_scanner_addresses(string input, string expected)
    {
        Assert.True(ScannerAddress.TryParse(input, out var uri));
        Assert.Equal(expected, uri.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("ftp://host")]
    [InlineData("http://")]
    public void Rejects_bad_addresses(string input) => Assert.False(ScannerAddress.TryParse(input, out _));

    [Fact]
    public void Region_is_clamped_to_the_scanner()
    {
        // Starts near the right edge, above the top, and is far too tall: it must be pulled inside the platen.
        var region = new ScanRegion(2500, -10, 500, 9999).ClampTo(2550, 4200);

        Assert.Equal(new ScanRegion(2500, 0, 50, 4200), region);
    }
}
