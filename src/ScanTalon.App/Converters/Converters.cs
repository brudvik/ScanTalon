using System.Globalization;
using System.Windows;
using System.Windows.Data;
using ScanTalon.App.ViewModels;

namespace ScanTalon.App.Converters;

/// <summary>Visible for true, collapsed for false (or the other way round with <see cref="Invert"/>).</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    /// <summary>Visible for false instead of true.</summary>
    public bool Invert { get; set; }

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value is Visibility.Visible) ^ Invert;
}

/// <summary>Collapsed when the value is null (or, inverted, when it is not).</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    /// <summary>Visible for null instead of for a value.</summary>
    public bool Invert { get; set; }

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value is not null) ^ Invert ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Not supported: a visibility cannot be turned back into the value.</summary>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Negates a boolean, e.g. to disable controls while <c>IsBusy</c> is true.</summary>
public sealed class InverseBoolConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>
/// The text of a combo box item (<see cref="IOption"/>) in the current language.
/// </summary>
/// <remarks>
/// Used in a multi-binding whose second binding is <c>Localizer.Instance.Culture</c>: that binding
/// carries no information the converter needs, but it makes WPF call the converter again when the
/// language changes, so the item texts switch language along with everything else.
/// </remarks>
public sealed class OptionTextConverter : IMultiValueConverter
{
    /// <inheritdoc />
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Length > 0 && values[0] is IOption option ? option.Text : values.FirstOrDefault()?.ToString() ?? "";

    /// <summary>Not supported: the text is display only.</summary>
    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
