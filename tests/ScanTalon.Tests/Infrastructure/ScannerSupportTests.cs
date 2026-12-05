using System.Net.Security;
using System.Xml.Linq;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Escl;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Covers what lets the app work with more scanners than the one it was built against: feeders that
/// scan both sides in one pass, scanners found over HTTPS (<c>_uscans</c>), and the self-signed
/// certificates those come with.
/// </summary>
public class ScannerSupportTests
{
    private static readonly XNamespace Scan = "http://schemas.hp.com/imaging/escl/2011/05/03";

    /// <summary>A minimal capabilities document; <paramref name="adf"/> is the content of scan:Adf.</summary>
    private static string Capabilities(string adf) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <scan:ScannerCapabilities xmlns:scan="{Scan}" xmlns:pwg="http://www.pwg.org/schemas/2010/12/sm">
          <pwg:Version>2.6</pwg:Version>
          <pwg:MakeAndModel>Example Duplex 2000</pwg:MakeAndModel>
          <scan:Adf>{adf}</scan:Adf>
        </scan:ScannerCapabilities>
        """;

    private const string InputCaps = """
        <scan:MaxWidth>2550</scan:MaxWidth><scan:MaxHeight>4200</scan:MaxHeight>
        <scan:SettingProfiles><scan:SettingProfile>
          <scan:ColorModes><scan:ColorMode>RGB24</scan:ColorMode></scan:ColorModes>
          <scan:SupportedResolutions><scan:DiscreteResolutions>
            <scan:DiscreteResolution><scan:XResolution>300</scan:XResolution><scan:YResolution>300</scan:YResolution></scan:DiscreteResolution>
          </scan:DiscreteResolutions></scan:SupportedResolutions>
        </scan:SettingProfile></scan:SettingProfiles>
        """;

    [Fact]
    public void A_feeder_with_duplex_caps_scans_both_sides_in_one_pass()
    {
        var caps = EsclXml.ParseCapabilities(Capabilities(
            $"<scan:AdfSimplexInputCaps>{InputCaps}</scan:AdfSimplexInputCaps><scan:AdfDuplexInputCaps>{InputCaps}</scan:AdfDuplexInputCaps>"));

        Assert.True(caps.Feeder!.SupportsDuplex);
        Assert.Equal([300], caps.Feeder.Resolutions);
    }

    [Fact]
    public void A_feeder_with_only_duplex_caps_is_still_a_feeder()
    {
        var caps = EsclXml.ParseCapabilities(Capabilities($"<scan:AdfDuplexInputCaps>{InputCaps}</scan:AdfDuplexInputCaps>"));

        Assert.NotNull(caps.Feeder);
        Assert.True(caps.Feeder.SupportsDuplex);
    }

    [Fact]
    public void Duplex_is_sent_last_and_only_when_asked_for()
    {
        var settings = new ScanSettings(ScanSource.Feeder, ColorMode.Color, 300, ScanIntent.Document, PaperSize.A4.ToRegion());

        var simplex = XDocument.Parse(EsclXml.BuildScanSettings(settings, "2.6")).Root!;
        var duplex = XDocument.Parse(EsclXml.BuildScanSettings(settings with { Duplex = true }, "2.6")).Root!;

        // A single-sided job stays exactly as before, so scanners that never saw the element are unaffected.
        Assert.Null(simplex.Element(Scan + "Duplex"));
        Assert.Equal("Duplex", duplex.Elements().Last().Name.LocalName);
        Assert.Equal("true", duplex.Element(Scan + "Duplex")!.Value);
    }

    [Fact]
    public void A_scanner_offering_both_http_and_https_is_listed_once_with_http()
    {
        ScannerInfo[] found =
        [
            new("Both", new Uri("https://192.168.1.20/eSCL/")),
            new("Both", new Uri("http://192.168.1.20/eSCL/")),
            new("Https only", new Uri("https://192.168.1.30/eSCL/")),
            new("Https only", new Uri("https://192.168.1.30/eSCL/")) // answered twice (retry)
        ];

        var kept = EsclDiscovery.PreferOnePerHost(found);

        Assert.Equal(["http://192.168.1.20/eSCL/", "https://192.168.1.30/eSCL/"], kept.Select(s => s.BaseUri.ToString()));
    }

    [Theory]
    [InlineData("http://192.168.1.20/eSCL/", "https://192.168.1.20/eSCL/")]
    [InlineData("http://printer.local:8443/scan/", "https://printer.local:8443/scan/")]
    public void A_typed_address_can_be_retried_over_https(string http, string expected) =>
        Assert.Equal(expected, ScannerAddress.WithHttps(new Uri(http)).ToString());

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.20.1.1", true)]
    [InlineData("169.254.10.10", true)] // link-local: a scanner without a DHCP server
    [InlineData("127.0.0.1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("printer.local", true)]
    [InlineData("printer", true)]
    [InlineData("scanner.lan", true)]
    [InlineData("printer.home.arpa", true)]
    [InlineData("scanner.internal", true)]
    [InlineData("172.32.0.1", false)] // just outside 172.16/12
    [InlineData("8.8.8.8", false)]
    [InlineData("scanner.example.com", false)]
    public void Only_local_hosts_count_as_local(string host, bool local) =>
        Assert.Equal(local, LocalCertificatePolicy.IsLocal(host));

    [Fact]
    public void Self_signed_certificates_are_accepted_from_local_scanners_only()
    {
        const SslPolicyErrors selfSigned = SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch;

        Assert.True(LocalCertificatePolicy.Accept(new Uri("https://192.168.1.20/eSCL/"), selfSigned));
        Assert.False(LocalCertificatePolicy.Accept(new Uri("https://scanner.example.com/eSCL/"), selfSigned));
        // A valid certificate is fine anywhere.
        Assert.True(LocalCertificatePolicy.Accept(new Uri("https://scanner.example.com/eSCL/"), SslPolicyErrors.None));
    }
}
