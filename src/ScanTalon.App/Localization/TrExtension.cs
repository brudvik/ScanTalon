using System.Windows.Data;
using System.Windows.Markup;

namespace ScanTalon.App.Localization;

/// <summary>
/// XAML markup extension for user-facing text: <c>Text="{loc:Tr Scanner_Title}"</c>.
/// </summary>
/// <remarks>
/// It produces a one-way binding to <c>Localizer.Instance[key]</c> rather than a fixed string, so the
/// text changes when the user picks another language. The key must exist in Strings.resx and
/// Strings.nb.resx; LocalizationTests checks every key used in XAML.
/// </remarks>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    /// <summary>For XAML's object-element syntax; prefer the constructor with the key.</summary>
    public TrExtension()
    {
    }

    /// <summary>Creates the extension for the text with <paramref name="key"/>.</summary>
    public TrExtension(string key)
    {
        Key = key;
    }

    /// <summary>The resource key, e.g. <c>Scanner_Title</c>.</summary>
    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Localizer.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
