using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ScanTalon.App.Controls;

/// <summary>
/// Shows its content fitted to the space, and lets the user zoom in to look closely (Ctrl + mouse wheel,
/// Ctrl + plus / minus, Ctrl+0 to fit again) and move around in the enlarged page.
/// </summary>
/// <remarks>
/// <para>
/// The content is given the size of the visible area times <see cref="Zoom"/>; content that stretches
/// to fit (an image with <c>Stretch="Uniform"</c>, the <see cref="CropSelector"/>) then simply draws
/// larger, and the scroll bars move over it. At zoom 1 the content fits exactly and there is nothing to
/// scroll. Zooming with the wheel keeps the point under the mouse in place, as in a photo viewer.
/// </para>
/// <para>
/// Moving around: the mouse wheel scrolls up and down, Shift + wheel sideways, and dragging with the
/// middle button moves the page. With <see cref="PanWithLeftButton"/> the left button drags too; it is
/// off where the left button marks an area.
/// </para>
/// </remarks>
public sealed class ZoomBox : ScrollViewer
{
    /// <summary>The largest zoom: 8 times the fitted size shows the dots of a 600 dpi scan.</summary>
    public const double MaxZoom = 8;

    /// <summary>How much larger 1 = fitted to the space.</summary>
    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(double), typeof(ZoomBox),
        new FrameworkPropertyMetadata(1.0, (d, _) => ((ZoomBox)d).ApplyZoom(), (_, value) => Math.Clamp((double)value, 1, MaxZoom)));

    /// <summary>Dragging with the left button moves the page (in the plain page view, not where an area is marked).</summary>
    public static readonly DependencyProperty PanWithLeftButtonProperty = DependencyProperty.Register(
        nameof(PanWithLeftButton), typeof(bool), typeof(ZoomBox), new PropertyMetadata(false));

    private Point? _panFrom;
    private Point _panOffset;

    /// <summary>Starts fitted, with scroll bars only when zoomed in.</summary>
    public ZoomBox()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Focusable = false;
        SizeChanged += (_, _) => ApplyZoom();
    }

    /// <inheritdoc cref="ZoomProperty" />
    public double Zoom
    {
        get => (double)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <inheritdoc cref="PanWithLeftButtonProperty" />
    public bool PanWithLeftButton
    {
        get => (bool)GetValue(PanWithLeftButtonProperty);
        set => SetValue(PanWithLeftButtonProperty, value);
    }

    /// <summary>One step larger (Ctrl + plus), about the middle of the view.</summary>
    public void ZoomIn() => ZoomAt(Zoom * 1.25, new Point(ViewportWidth / 2, ViewportHeight / 2));

    /// <summary>One step smaller (Ctrl + minus).</summary>
    public void ZoomOut() => ZoomAt(Zoom / 1.25, new Point(ViewportWidth / 2, ViewportHeight / 2));

    /// <summary>Back to fitted (Ctrl+0).</summary>
    public void Fit() => Zoom = 1;

    /// <summary>Ctrl + wheel zooms about the mouse; Shift + wheel scrolls sideways; the plain wheel scrolls.</summary>
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ZoomAt(Zoom * (e.Delta > 0 ? 1.2 : 1 / 1.2), e.GetPosition(this));
            e.Handled = true;
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            ScrollToHorizontalOffset(HorizontalOffset - e.Delta);
            e.Handled = true;
        }
        else base.OnPreviewMouseWheel(e);
    }

    /// <summary>Starts moving the page with the middle button, or the left one where that is allowed.</summary>
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        var pan = e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left && PanWithLeftButton && Zoom > 1;
        if (pan && CaptureMouse())
        {
            _panFrom = e.GetPosition(this);
            _panOffset = new Point(HorizontalOffset, VerticalOffset);
            Cursor = Cursors.SizeAll;
            e.Handled = true;
        }
        base.OnPreviewMouseDown(e);
    }

    /// <summary>Moves the page with the mouse while a drag is on.</summary>
    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        if (_panFrom is { } from)
        {
            var now = e.GetPosition(this);
            ScrollToHorizontalOffset(_panOffset.X - (now.X - from.X));
            ScrollToVerticalOffset(_panOffset.Y - (now.Y - from.Y));
            e.Handled = true;
        }
        base.OnPreviewMouseMove(e);
    }

    /// <summary>Ends a drag.</summary>
    protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
    {
        if (_panFrom is not null)
        {
            _panFrom = null;
            Cursor = null;
            ReleaseMouseCapture();
            e.Handled = true;
        }
        base.OnPreviewMouseUp(e);
    }

    /// <summary>Changes the zoom so that <paramref name="at"/> (in this control) shows the same spot of the page as before.</summary>
    private void ZoomAt(double zoom, Point at)
    {
        var old = Zoom;
        // Where the point is on the page, as a fraction of the page.
        var fx = (HorizontalOffset + at.X) / Math.Max(1, ExtentWidth);
        var fy = (VerticalOffset + at.Y) / Math.Max(1, ExtentHeight);
        Zoom = zoom;
        if (Zoom == old) return;
        UpdateLayout();
        ScrollToHorizontalOffset(fx * ExtentWidth - at.X);
        ScrollToVerticalOffset(fy * ExtentHeight - at.Y);
    }

    /// <summary>Gives the content the visible size times the zoom.</summary>
    private void ApplyZoom()
    {
        if (Content is not FrameworkElement content || ActualWidth <= 0 || ActualHeight <= 0) return;
        // At zoom 1 the content fills the space, so no scroll bar takes room from it.
        HorizontalScrollBarVisibility = VerticalScrollBarVisibility = Zoom > 1 ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        content.Width = ActualWidth * Zoom;
        content.Height = ActualHeight * Zoom;
    }
}
