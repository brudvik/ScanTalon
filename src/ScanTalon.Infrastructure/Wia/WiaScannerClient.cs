using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ScanTalon.Application.Abstractions;
using ScanTalon.Domain;
using ScanTalon.Domain.Scanning;
using ScanTalon.Infrastructure.Imaging;
using Microsoft.Extensions.Logging;
using Windows.Devices.Enumeration;
using Windows.Devices.Scanners;
using Windows.Storage;

namespace ScanTalon.Infrastructure.Wia;

/// <summary>
/// Scans with scanners installed in Windows, through the Windows scanner service (WIA) and its WinRT
/// API <see cref="ImageScanner"/>: USB scanners, and network scanners that were added in Windows.
/// </summary>
/// <remarks>
/// <para>
/// WIA works differently from eSCL in ways the rest of the app does not need to know about:
/// </para>
/// <list type="bullet">
/// <item>A scan writes all pages to a folder and returns when the job is done, so pages from the feeder
/// arrive together at the end rather than one by one. They are read from a temporary folder and yielded
/// in order; the folder is removed afterwards.</item>
/// <item>The driver chooses the file format from what it supports. JPEG is asked for, because the PDF
/// embeds JPEGs as they are; other formats (PNG, BMP) are converted to JPEG.</item>
/// <item>There is no status resource. The status only tells whether the scanner is still there; problems
/// such as an empty feeder or a jam come as WIA errors from the scan, translated by <see cref="WiaErrors"/>.</item>
/// </list>
/// </remarks>
internal sealed class WiaScannerClient(ILogger<WiaScannerClient> logger) : IScannerClient
{
    /// <summary>Capabilities per address; they describe the hardware and are read once per run.</summary>
    private readonly ConcurrentDictionary<Uri, ScannerCapabilities> _capabilities = new();

    /// <inheritdoc />
    /// <exception cref="DomainException"><see cref="ErrorCode.ScannerDisconnected"/> when the scanner is not available.</exception>
    public async Task<ScannerCapabilities> GetCapabilitiesAsync(Uri scanner, CancellationToken cancellationToken)
    {
        if (_capabilities.TryGetValue(scanner, out var cached)) return cached;

        var device = await OpenAsync(scanner, cancellationToken);
        ScannerCapabilities capabilities;
        try
        {
            var info = await DeviceInformation.CreateFromIdAsync(WiaAddress.DeviceId(scanner)).AsTask(cancellationToken);
            capabilities = new ScannerCapabilities(
                MakeAndModel: info.Name,
                Version: "WIA",
                Platen: device.IsScanSourceSupported(ImageScannerScanSource.Flatbed) ? Describe(device.FlatbedConfiguration, duplex: false) : null,
                Feeder: device.IsScanSourceSupported(ImageScannerScanSource.Feeder)
                    ? Describe(device.FeederConfiguration, device.FeederConfiguration.CanScanDuplex)
                    : null,
                FeederCapacity: 0);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or DomainException))
        {
            // The driver failed while being asked about itself: to the user, it is not usable right now.
            logger.LogWarning("Reading the WIA capabilities failed with 0x{HResult:X8}: {Message}", ex.HResult, ex.Message);
            throw new DomainException(ErrorCode.ScannerDisconnected);
        }
        _capabilities[scanner] = capabilities;
        return capabilities;
    }

    /// <summary>
    /// Idle when the scanner is installed and enabled. WIA has no live status, so whether paper is in the
    /// feeder is unknown (reported as loaded, with no feeder state); the scan itself reports an empty feeder.
    /// </summary>
    /// <exception cref="DomainException"><see cref="ErrorCode.ScannerDisconnected"/> when the scanner is unplugged or removed.</exception>
    public async Task<ScannerStatus> GetStatusAsync(Uri scanner, CancellationToken cancellationToken)
    {
        DeviceInformation? info;
        try
        {
            info = await DeviceInformation.CreateFromIdAsync(WiaAddress.DeviceId(scanner)).AsTask(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            info = null; // the device id is no longer known to Windows
        }
        if (info is not { IsEnabled: true }) throw new DomainException(ErrorCode.ScannerDisconnected);
        return new ScannerStatus(ScannerState.Idle, FeederLoaded: true, FeederState: null);
    }

    /// <inheritdoc />
    /// <exception cref="DomainException">
    /// The scanner has no such source, cannot scan both sides in one pass, is not available, or WIA
    /// reported a condition the user can fix (see <see cref="WiaErrors"/>).
    /// </exception>
    public async IAsyncEnumerable<byte[]> ScanAsync(Uri scanner, ScanSettings settings, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var device = await OpenAsync(scanner, cancellationToken);
        var source = settings.Source == ScanSource.Feeder ? ImageScannerScanSource.Feeder : ImageScannerScanSource.Flatbed;
        if (!device.IsScanSourceSupported(source))
            throw new DomainException(settings.Source == ScanSource.Feeder ? ErrorCode.NoFeeder : ErrorCode.NoPlaten);
        ConfigureOrExplain(device, source, settings);

        var folder = Path.Combine(Path.GetTempPath(), "ScanTalon", "wia-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var files = await ScanToFolderAsync(device, source, settings.Source, folder, cancellationToken);
            if (files.Count == 0)
                throw new DomainException(settings.Source == ScanSource.Feeder ? ErrorCode.NoPagesFromFeeder : ErrorCode.NoImageReceived);

            foreach (var file in files)
                yield return await ReadAsJpegAsync(file, settings.Resolution, cancellationToken);
        }
        finally
        {
            TryDelete(folder);
        }
    }

    /// <summary>Runs the scan into <paramref name="folder"/> and returns the page files in scan order.</summary>
    private async Task<IReadOnlyList<string>> ScanToFolderAsync(
        ImageScanner device, ImageScannerScanSource source, ScanSource scanSource, string folder, CancellationToken cancellationToken)
    {
        try
        {
            var target = await StorageFolder.GetFolderFromPathAsync(folder).AsTask(cancellationToken);
            // Cancelling the task cancels the WIA operation, which stops the scanner.
            var result = await device.ScanFilesToFolderAsync(source, target).AsTask(cancellationToken);
            logger.LogInformation("WIA scan finished: {Count} page(s)", result.ScannedFiles.Count);
            return result.ScannedFiles.Select(f => f.Path).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException && WiaErrors.Translate(ex, scanSource) is { } domain)
        {
            logger.LogWarning("WIA scan failed with 0x{HResult:X8}: {Message}", ex.HResult, ex.Message);
            throw domain;
        }
    }

    /// <summary>
    /// <see cref="Configure"/>, with driver failures turned into errors the user can act on: a WIA error
    /// the app knows (see <see cref="WiaErrors"/>), otherwise "settings not supported".
    /// </summary>
    private void ConfigureOrExplain(ImageScanner device, ImageScannerScanSource source, ScanSettings settings)
    {
        try
        {
            Configure(device, source, settings);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            logger.LogWarning("WIA configuration failed with 0x{HResult:X8}: {Message}", ex.HResult, ex.Message);
            throw WiaErrors.Translate(ex, settings.Source) ?? new DomainException(ErrorCode.SettingsNotSupported);
        }
    }

    /// <summary>
    /// Applies the settings to the source's configuration: format, colour, resolution, area and, for the
    /// feeder, one-pass duplex and "all pages".
    /// </summary>
    private void Configure(ImageScanner device, ImageScannerScanSource source, ScanSettings settings)
    {
        IImageScannerSourceConfiguration config = source == ImageScannerScanSource.Feeder ? device.FeederConfiguration : device.FlatbedConfiguration;

        config.Format = new[] { ImageScannerFormat.Jpeg, ImageScannerFormat.Png }.FirstOrDefault(config.IsFormatSupported, ImageScannerFormat.DeviceIndependentBitmap);
        var mode = settings.ColorMode == ColorMode.Grayscale ? ImageScannerColorMode.Grayscale : ImageScannerColorMode.Color;
        if (config.IsColorModeSupported(mode)) config.ColorMode = mode;
        // The page's size in the PDF is computed from the resolution asked for, so a driver that rounds
        // it to another value would make every page too large or too small: refuse instead.
        if (!Accepts(config, settings.Resolution))
        {
            logger.LogWarning("WIA scanner uses {Actual} dpi instead of {Desired}", config.ActualResolution.DpiX, settings.Resolution);
            throw new DomainException(ErrorCode.SettingsNotSupported);
        }

        // Keep the area inside what the driver reports (when it reports anything), since some drivers
        // refuse a region that is a hair larger than their glass.
        var region = settings.Region;
        const double inch = ScanRegion.UnitsPerInch;
        var max = config.MaxScanArea;
        var width = max.Width > 0 ? Math.Min(region.Width / inch, max.Width - region.X / inch) : region.Width / inch;
        var height = max.Height > 0 ? Math.Min(region.Height / inch, max.Height - region.Y / inch) : region.Height / inch;
        config.SelectedScanRegion = new Windows.Foundation.Rect(region.X / inch, region.Y / inch, Math.Max(0.1, width), Math.Max(0.1, height));

        if (source != ImageScannerScanSource.Feeder)
        {
            if (settings.Duplex) throw new DomainException(ErrorCode.DuplexNeedsFeeder);
            return;
        }
        var feeder = device.FeederConfiguration;
        if (settings.Duplex && !feeder.CanScanDuplex) throw new DomainException(ErrorCode.DuplexNotSupported);
        if (feeder.CanScanDuplex) feeder.Duplex = settings.Duplex;
        feeder.MaxNumberOfPages = 0; // every sheet in the feeder
    }

    /// <summary>The page as JPEG bytes: the file itself when it is a JPEG, otherwise converted at <paramref name="dpi"/>.</summary>
    private static async Task<byte[]> ReadAsJpegAsync(string file, int dpi, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(file, cancellationToken);
        if (bytes is [0xFF, 0xD8, ..]) return bytes;

        var converted = file + ".jpg";
        var image = await WindowsImageCodec.LoadBgraAsync(file, maxWidth: null, cancellationToken);
        await WindowsImageCodec.SaveJpegAsync(image, dpi, converted, cancellationToken);
        return await File.ReadAllBytesAsync(converted, cancellationToken);
    }

    /// <summary>The scanner behind <paramref name="scanner"/>, or <see cref="ErrorCode.ScannerDisconnected"/>.</summary>
    private static async Task<ImageScanner> OpenAsync(Uri scanner, CancellationToken cancellationToken)
    {
        try
        {
            return await ImageScanner.FromIdAsync(WiaAddress.DeviceId(scanner)).AsTask(cancellationToken)
                   ?? throw new DomainException(ErrorCode.ScannerDisconnected);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or DomainException))
        {
            throw new DomainException(ErrorCode.ScannerDisconnected);
        }
    }

    /// <summary>Removes the temporary folder; a leftover is harmless, so failures are only logged.</summary>
    private void TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogInformation("Could not remove {Folder}: {Message}", folder, ex.Message);
        }
    }

    /// <summary>Reads one source's WIA configuration into <see cref="InputCapabilities"/>.</summary>
    private static InputCapabilities Describe(IImageScannerSourceConfiguration config, bool duplex) => WiaCapabilities.Build(
        config.MinScanArea.Width, config.MinScanArea.Height, config.MaxScanArea.Width, config.MaxScanArea.Height,
        (int)config.MinResolution.DpiX, (int)config.MaxResolution.DpiX,
        config.IsColorModeSupported(ImageScannerColorMode.Color), config.IsColorModeSupported(ImageScannerColorMode.Grayscale),
        duplex, dpi => Accepts(config, dpi));

    /// <summary>True when the driver scans at exactly <paramref name="dpi"/> (it leaves it set as the desired resolution).</summary>
    /// <remarks>Drivers round an unsupported value to one they support and report it as the actual resolution.</remarks>
    private static bool Accepts(IImageScannerSourceConfiguration config, int dpi)
    {
        config.DesiredResolution = new ImageScannerResolution { DpiX = dpi, DpiY = dpi };
        return (int)Math.Round(config.ActualResolution.DpiX) == dpi && (int)Math.Round(config.ActualResolution.DpiY) == dpi;
    }
}
