using ScanTalon.App.Resources;
using ScanTalon.Domain;

namespace ScanTalon.App.Localization;

/// <summary>
/// Small helpers for building user-facing sentences from the resource texts in the current language.
/// </summary>
public static class Text
{
    /// <summary>Fills the placeholders of a resource text, e.g. <c>Text.Format(Strings.Status_PageOf, 3, 5)</c>.</summary>
    /// <remarks>Numbers are formatted with the user's regional settings, like the rest of Windows.</remarks>
    public static string Format(string template, params object?[] arguments) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, template, arguments);

    /// <summary>"1 page" / "3 pages" ("1 side" / "3 sider").</summary>
    public static string Pages(int count) => Plural(count, Strings.Pages_None, Strings.Pages_One, Strings.Pages_Many);

    /// <summary>"850 kB" or "2.4 MB", for file sizes (1 MB = 1024 × 1024 bytes, as Explorer counts).</summary>
    public static string FileSize(long bytes) => bytes < 1024 * 1024
        ? Format(Strings.Size_KB, Math.Max(1, bytes / 1024.0))
        : Format(Strings.Size_MB, bytes / (1024.0 * 1024.0));

    /// <summary>
    /// Chooses between texts for none, one and many. English and Norwegian only distinguish one from
    /// many, so this covers both languages without a general plural engine.
    /// </summary>
    /// <param name="count">The number the sentence is about.</param>
    /// <param name="none">Text for 0, or null to use <paramref name="many"/>.</param>
    /// <param name="one">Text for exactly 1.</param>
    /// <param name="many">Text for any other number; <c>{0}</c> is replaced by the number.</param>
    public static string Plural(int count, string? none, string one, string many) => count switch
    {
        0 when none is not null => none,
        1 => one,
        _ => Format(many, count)
    };

    /// <summary>The user-facing text for a failure from the lower layers (resource key <c>Error_&lt;Code&gt;</c>).</summary>
    public static string Error(DomainException error)
    {
        var template = Localizer.Instance["Error_" + error.Code];
        return error.Arguments.Count == 0 ? template : Format(template, [.. error.Arguments]);
    }
}
