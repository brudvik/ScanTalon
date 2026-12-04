using ScanTalon.App.Localization;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.App.ViewModels;

/// <summary>Something shown as a line in a combo box.</summary>
/// <remarks>
/// Combo boxes show <see cref="Text"/> through the shared <c>OptionTemplate</c> (Themes/Styles.xaml),
/// which also listens to <see cref="Localizer.Culture"/>. That way the items change language together
/// with the rest of the window, without rebuilding the lists (which would disturb the selection).
/// </remarks>
public interface IOption
{
    /// <summary>The text the user reads, in the current language.</summary>
    string Text { get; }
}

/// <summary>A choice in a combo box: the text the user reads and the value behind it.</summary>
/// <typeparam name="T">The type of the value, e.g. <see cref="ScanSource"/>.</typeparam>
/// <param name="Value">What choosing this option means.</param>
/// <param name="TextKey">Resource key of a translated text; takes precedence over <paramref name="FixedText"/>.</param>
/// <param name="FixedText">Text that is the same in every language, e.g. a scanner model name.</param>
public sealed record Option<T>(T Value, string? TextKey = null, string? FixedText = null) : IOption
{
    /// <inheritdoc />
    public string Text => TextKey is not null ? Localizer.Instance[TextKey] : FixedText ?? Value?.ToString() ?? "";

    /// <summary>The text, so keyboard search and screen readers in the combo box see it too.</summary>
    public override string ToString() => Text;
}

/// <summary>A choice of scan size: a paper size, the whole glass, or the area marked on the preview.</summary>
/// <param name="Key">Stable identity that is remembered between sessions: a paper name, <see cref="FullKey"/> or <see cref="SelectionKey"/>.</param>
/// <param name="Region">The area to scan; null for <see cref="SelectionKey"/>, whose area comes from the marking.</param>
/// <param name="TextKey">Resource key of a translated text.</param>
/// <param name="FixedText">Text that is the same in every language (paper names such as "A4").</param>
public sealed record SizeOption(string Key, ScanRegion? Region, string? TextKey = null, string? FixedText = null) : IOption
{
    /// <summary>Key of the "marked area" option.</summary>
    public const string SelectionKey = "selection";

    /// <summary>Key of the "whole glass" option.</summary>
    public const string FullKey = "full";

    /// <summary>True for the "marked area" option.</summary>
    public bool IsSelection => Key == SelectionKey;

    /// <inheritdoc />
    public string Text => TextKey is not null ? Localizer.Instance[TextKey] : FixedText ?? Key;

    /// <summary>The text, so keyboard search and screen readers in the combo box see it too.</summary>
    public override string ToString() => Text;
}
