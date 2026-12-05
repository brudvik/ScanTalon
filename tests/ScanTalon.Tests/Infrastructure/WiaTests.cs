using System.Runtime.InteropServices;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Wia;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>
/// Covers the parts of the Windows scanner (WIA) support that need no scanner: addresses for
/// installed scanners, translating what a driver reports into capabilities, and translating WIA
/// error codes into messages the user can act on.
/// </summary>
/// <remarks>The scanning itself needs a real device and is not covered by automated tests.</remarks>
public class WiaTests
{
    /// <summary>A typical device id: backslashes, braces and '#', which plain URIs would mangle.</summary>
    private const string DeviceId = @"\\?\SWD#DAFWSDProvider#urn:uuid:1234#{6bdd1fc6-810f-11d0-bec7-08002be2092f}\0000";

    [Fact]
    public void A_device_id_survives_the_round_trip_through_an_address()
    {
        var uri = WiaAddress.Build(DeviceId);

        Assert.True(WiaAddress.IsWia(uri));
        Assert.Equal(DeviceId, WiaAddress.DeviceId(uri));
        // Saved in the settings as text and read back at the next start.
        Assert.True(WiaAddress.TryParse(uri.ToString(), out var parsed));
        Assert.Equal(uri, parsed);
    }

    [Theory]
    [InlineData("http://192.168.1.20/eSCL/")]
    [InlineData("wia://scanner/")]
    [InlineData("wia://scanner/not*base64")]
    [InlineData(null)]
    public void Other_addresses_are_not_windows_scanners(string? text) => Assert.False(WiaAddress.TryParse(text, out _));

    [Fact]
    public void Driver_values_become_capabilities_in_scanner_units()
    {
        var input = WiaCapabilities.Build(0.5, 0.5, 8.5, 11.69, minDpi: 50, maxDpi: 600, color: true, grayscale: true, duplex: true);

        Assert.Equal(2550, input.MaxWidth);
        Assert.Equal(3507, input.MaxHeight);
        Assert.Equal([75, 100, 150, 200, 300, 400, 600], input.Resolutions);
        Assert.Equal([ColorMode.Color, ColorMode.Grayscale], input.ColorModes);
        Assert.True(input.SupportsDuplex);
    }

    [Fact]
    public void Missing_driver_values_get_sensible_defaults()
    {
        var input = WiaCapabilities.Build(0, 0, 0, 0, minDpi: 0, maxDpi: 0, color: false, grayscale: false, duplex: false);

        Assert.Equal(2550, input.MaxWidth); // Letter width
        Assert.Equal(4200, input.MaxHeight); // Legal length
        Assert.Equal([150, 300, 600], input.Resolutions);
        Assert.Equal([ColorMode.Color], input.ColorModes);
    }

    [Fact]
    public void An_unusual_resolution_range_still_offers_something() =>
        Assert.Equal([110, 140], WiaCapabilities.Resolutions(110, 140));

    [Theory]
    [InlineData(0x80210003, ScanSource.Feeder, ErrorCode.FeederEmpty)]
    [InlineData(0x80210003, ScanSource.Platen, ErrorCode.NoImageReceived)]
    [InlineData(0x80210002, ScanSource.Feeder, ErrorCode.ScannerStopped)]
    [InlineData(0x80210006, ScanSource.Platen, ErrorCode.ScannerBusy)]
    [InlineData(0x80210005, ScanSource.Platen, ErrorCode.ScannerDisconnected)]
    [InlineData(0x80210016, ScanSource.Platen, ErrorCode.ScannerNotReady)]
    public void Wia_errors_become_messages_the_user_can_act_on(uint hresult, ScanSource source, ErrorCode expected) =>
        Assert.Equal(expected, WiaErrors.Translate(new COMException("WIA", unchecked((int)hresult)), source)?.Code);

    [Fact]
    public void Unknown_errors_are_left_alone() =>
        Assert.Null(WiaErrors.Translate(new InvalidOperationException(), ScanSource.Platen));

    [Fact]
    public void A_windows_scanner_is_listed_by_name_alone() =>
        Assert.Equal("Example Scanner", new ScannerInfo("Example Scanner", WiaAddress.Build(DeviceId)).ToString());
}
