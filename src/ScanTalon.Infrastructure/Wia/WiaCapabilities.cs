using ScanTalon.Domain.Scanning;

namespace ScanTalon.Infrastructure.Wia;

/// <summary>
/// Translates what a Windows (WIA) scanner reports about a source into the app's
/// <see cref="InputCapabilities"/>, which were modelled on eSCL.
/// </summary>
/// <remarks>
/// <para>
/// The differences: WIA gives sizes in inches (eSCL in 1/300 inch) and resolutions as a range (eSCL as
/// a list). The app offers resolutions in a list, so the usual scanner steps within the range are
/// offered.
/// </para>
/// <para>
/// Drivers do not always fill in these values. Where a value is missing (zero), a sensible default is
/// used rather than refusing the scanner: Letter width by Legal length and 150–600 dpi.
/// </para>
/// </remarks>
internal static class WiaCapabilities
{
    /// <summary>The resolutions offered when they lie in the scanner's range; the steps most scanners use.</summary>
    private static readonly int[] CommonResolutions = [75, 100, 150, 200, 300, 400, 600, 1200];

    /// <summary>Builds the capabilities of one source from the values its WIA configuration reports.</summary>
    /// <param name="minWidth">Smallest scan width in inches.</param>
    /// <param name="minHeight">Smallest scan height in inches.</param>
    /// <param name="maxWidth">Largest scan width in inches.</param>
    /// <param name="maxHeight">Largest scan height in inches.</param>
    /// <param name="minDpi">Lowest resolution.</param>
    /// <param name="maxDpi">Highest resolution.</param>
    /// <param name="color">Whether colour is supported.</param>
    /// <param name="grayscale">Whether grayscale is supported.</param>
    /// <param name="duplex">Whether the source scans both sides in one pass (feeders only).</param>
    /// <param name="accepts">
    /// Asks the driver whether it scans at exactly this resolution; null accepts every value in the range.
    /// Many drivers only take certain steps and silently round the others, which would give the page the
    /// wrong physical size (it is sized from the resolution asked for), so only exact matches are offered.
    /// When the driver accepts none of them, the unfiltered list is kept so there is still a choice.
    /// </param>
    public static InputCapabilities Build(
        double minWidth, double minHeight, double maxWidth, double maxHeight,
        int minDpi, int maxDpi, bool color, bool grayscale, bool duplex, Func<int, bool>? accepts = null)
    {
        var resolutions = Resolutions(minDpi, maxDpi);
        if (accepts is not null)
        {
            var exact = resolutions.Where(accepts).ToList();
            if (exact.Count > 0) resolutions = exact;
        }

        List<ColorMode> modes = [];
        if (color) modes.Add(ColorMode.Color);
        if (grayscale) modes.Add(ColorMode.Grayscale);

        return new InputCapabilities(
            MinWidth: ToUnits(minWidth, 0.1),
            MaxWidth: ToUnits(maxWidth, 8.5),
            MinHeight: ToUnits(minHeight, 0.1),
            MaxHeight: ToUnits(maxHeight, 14),
            Resolutions: resolutions,
            // Every scanner can do one of them; colour is the safe guess when the driver says nothing.
            ColorModes: modes.Count > 0 ? modes : [ColorMode.Color],
            SupportsDuplex: duplex);
    }

    /// <summary>The common resolutions within <paramref name="minDpi"/>–<paramref name="maxDpi"/>.</summary>
    /// <remarks>
    /// When no common step lies in the range (an unusual scanner), its own lowest and highest values are
    /// offered instead, so there is always something to choose.
    /// </remarks>
    public static IReadOnlyList<int> Resolutions(int minDpi, int maxDpi)
    {
        if (minDpi <= 0 || maxDpi <= 0 || maxDpi < minDpi) return [150, 300, 600];
        var common = CommonResolutions.Where(r => r >= minDpi && r <= maxDpi).ToList();
        return common.Count > 0 ? common : new[] { minDpi, maxDpi }.Distinct().ToList();
    }

    /// <summary>Inches to 1/300 inch, with <paramref name="fallbackInches"/> when the driver reported nothing.</summary>
    private static int ToUnits(double inches, double fallbackInches) =>
        (int)Math.Round((inches > 0 ? inches : fallbackInches) * ScanRegion.UnitsPerInch);
}
