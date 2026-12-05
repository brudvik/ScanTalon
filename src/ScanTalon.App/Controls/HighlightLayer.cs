using System.Windows;
using System.Windows.Media;

namespace ScanTalon.App.Controls;

/// <summary>
/// Draws search hits over a page: every hit lightly, the current one strongly. Lies on top of the page
/// image in the same grid cell, so it has the size the page is shown at.
/// </summary>
/// <remarks>
/// The boxes are fractions (0–1) of the page as shown, so they need no knowledge of the image's pixel
/// size and follow the page as the window is resized. The layer ignores the mouse, so the page below
/// works as usual.
/// </remarks>
public sealed class HighlightLayer : FrameworkElement
{
    /// <summary>Identifies the <see cref="Boxes"/> dependency property.</summary>
    public static readonly DependencyProperty BoxesProperty = DependencyProperty.Register(
        nameof(Boxes), typeof(IReadOnlyList<Rect>), typeof(HighlightLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Identifies the <see cref="Current"/> dependency property.</summary>
    public static readonly DependencyProperty CurrentProperty = DependencyProperty.Register(
        nameof(Current), typeof(IReadOnlyList<Rect>), typeof(HighlightLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Marker yellow, see-through so the word stays readable.</summary>
    private static readonly Brush HitFill = Frozen(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xD5, 0x00)));

    /// <summary>Orange for the hit the search is at, with a frame so it stands out among the others.</summary>
    private static readonly Brush CurrentFill = Frozen(new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0x8C, 0x00)));

    private static readonly Pen CurrentPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xE0, 0x6A, 0x00)), 2));

    /// <summary>Creates the layer; it never takes the mouse.</summary>
    public HighlightLayer() => IsHitTestVisible = false;

    /// <summary>Every hit on the page, in fractions of the page.</summary>
    public IReadOnlyList<Rect>? Boxes
    {
        get => (IReadOnlyList<Rect>?)GetValue(BoxesProperty);
        set => SetValue(BoxesProperty, value);
    }

    /// <summary>The words of the current hit, in fractions of the page.</summary>
    public IReadOnlyList<Rect>? Current
    {
        get => (IReadOnlyList<Rect>?)GetValue(CurrentProperty);
        set => SetValue(CurrentProperty, value);
    }

    /// <summary>Draws the boxes scaled to the layer's size, a little larger than the words so they are not cut tight.</summary>
    /// <param name="drawingContext">Where to draw.</param>
    protected override void OnRender(DrawingContext drawingContext)
    {
        foreach (var box in Boxes ?? []) drawingContext.DrawRectangle(HitFill, null, Scale(box));
        foreach (var box in Current ?? []) drawingContext.DrawRectangle(CurrentFill, CurrentPen, Scale(box));
    }

    private Rect Scale(Rect box)
    {
        var rect = new Rect(box.X * ActualWidth, box.Y * ActualHeight, box.Width * ActualWidth, box.Height * ActualHeight);
        rect.Inflate(2, 2);
        return rect;
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
