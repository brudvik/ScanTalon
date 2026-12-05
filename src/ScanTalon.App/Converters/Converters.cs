using System.Globalization;
using System.Windows;
using System.Windows.Data;
using ScanTalon.App.Resources;
using ScanTalon.App.ViewModels;
using ScanTalon.Infrastructure.Wia;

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
    /// <remarks>An empty text counts as null, so a heading with nothing to say takes no room.</remarks>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value is not null and not "") ^ Invert ? Visibility.Visible : Visibility.Collapsed;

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

/// <summary>
/// How a scanner in the list is reached, shown under its name: the host of a network scanner
/// ("192.168.1.20", with "· HTTPS" when it is reached over HTTPS), or "Windows scanner driver" for a
/// scanner installed in Windows (USB).
/// </summary>
/// <remarks>
/// A multi-binding like <see cref="OptionTextConverter"/>: the second value is the current culture,
/// which makes the text follow a language change.
/// </remarks>
public sealed class ScannerConnectionConverter : IMultiValueConverter
{
    /// <inheritdoc />
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture) => values.FirstOrDefault() switch
    {
        Uri uri when WiaAddress.IsWia(uri) => Strings.Scanner_ViaWindows,
        Uri { Scheme: "https" } uri => $"{uri.Host} · HTTPS",
        Uri uri => uri.Host,
        _ => ""
    };

    /// <summary>Not supported: the text is display only.</summary>
    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>An indeterminate progress bar on the taskbar button while busy, none otherwise.</summary>
public sealed class BusyToTaskbarProgressConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? System.Windows.Shell.TaskbarItemProgressState.Indeterminate : System.Windows.Shell.TaskbarItemProgressState.None;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
