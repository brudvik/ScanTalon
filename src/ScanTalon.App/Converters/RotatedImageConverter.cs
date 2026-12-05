using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScanTalon.App.Converters;

/// <summary>
/// Turns an image by a page's rotation (0, 90, 180, 270), so a marking drawn on it is in the page as shown.
/// Values: the image, then the rotation in degrees.
/// </summary>
/// <remarks>
/// The page view turns the image with a layout transform, but the crop marker needs the turned picture
/// itself: its marking is measured in fractions of the image it shows. A quarter-turn
/// <see cref="TransformedBitmap"/> costs nothing until it is drawn.
/// </remarks>
public sealed class RotatedImageConverter : IMultiValueConverter
{
    /// <inheritdoc />
    public object? Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not BitmapSource image) return null;
        var degrees = values[1] is int rotation ? rotation : 0;
        if (degrees % 360 == 0) return image;
        var turned = new TransformedBitmap(image, new RotateTransform(degrees));
        turned.Freeze();
        return turned;
    }

    /// <inheritdoc />
    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
