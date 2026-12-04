using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ScanTalon.App.Controls;

/// <summary>
/// Shows an image and lets the user drag out a rectangle on it.
/// <see cref="Selection"/> is in fractions (0–1) of the image, so it does not depend on the image's pixel size.
/// Double-click clears the selection.
/// </summary>
public sealed class CropSelector : Grid
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(CropSelector),
        new PropertyMetadata(null, (d, _) => ((CropSelector)d).OnSourceChanged()));

    public static readonly DependencyProperty SelectionProperty = DependencyProperty.Register(
        nameof(Selection), typeof(Rect), typeof(CropSelector),
        new FrameworkPropertyMetadata(Rect.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) => ((CropSelector)d).UpdateOverlay()));

    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent, Cursor = Cursors.Cross };
    private readonly Path _shade = new() { Fill = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), IsHitTestVisible = false };
    private readonly Rectangle _frame = new()
    {
        Stroke = Brushes.White,
        StrokeThickness = 2,
        StrokeDashArray = [4, 3],
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    };
    private readonly Grid _surface = new();
    private Point? _dragStart;
    private Point? _moveFrom;
    private Rect? _moveOriginal;

    public CropSelector()
    {
        _canvas.Children.Add(_shade);
        _canvas.Children.Add(_frame);
        _surface.Children.Add(_image);
        _surface.Children.Add(_canvas);
        Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _surface });

        _canvas.MouseLeftButtonDown += OnMouseDown;
        _canvas.MouseMove += OnMouseMove;
        _canvas.MouseLeftButtonUp += OnMouseUp;
    }

    public ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public Rect Selection
    {
        get => (Rect)GetValue(SelectionProperty);
        set => SetValue(SelectionProperty, value);
    }

    /// <summary>Pixel size of the bitmap (not its DPI-scaled size), so coordinates match the scanned pixels.</summary>
    private Size ImageSize => Source switch
    {
        System.Windows.Media.Imaging.BitmapSource b => new Size(b.PixelWidth, b.PixelHeight),
        { } s => new Size(s.Width, s.Height),
        _ => Size.Empty
    };

    private void OnSourceChanged()
    {
        _image.Source = Source;
        var size = ImageSize;
        _surface.Width = size.IsEmpty ? 0 : size.Width;
        _surface.Height = size.IsEmpty ? 0 : size.Height;
        // The frame is drawn in image pixels; keep its line about 2 screen pixels whatever the scale.
        _frame.StrokeThickness = size.IsEmpty ? 2 : Math.Max(1, size.Width / 400);
        UpdateOverlay();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ImageSize.IsEmpty) return;
        if (e.ClickCount == 2)
        {
            Selection = Rect.Empty;
            return;
        }
        var point = Clamp(e.GetPosition(_canvas));
        var current = SelectionInPixels();
        if (current is { } rect && rect.Contains(point))
        {
            // Grab the existing selection and move it.
            _moveFrom = point;
            _moveOriginal = rect;
        }
        else
        {
            _dragStart = point;
        }
        _canvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        var point = Clamp(e.GetPosition(_canvas));
        if (_moveFrom is { } from && _moveOriginal is { } original)
        {
            var size = ImageSize;
            var x = Math.Clamp(original.X + point.X - from.X, 0, size.Width - original.Width);
            var y = Math.Clamp(original.Y + point.Y - from.Y, 0, size.Height - original.Height);
            SetSelectionFromPixels(new Rect(x, y, original.Width, original.Height));
            return;
        }
        if (_dragStart is { } start)
        {
            SetSelectionFromPixels(new Rect(start, point));
            return;
        }
        _canvas.Cursor = SelectionInPixels() is { } rect && rect.Contains(point) ? Cursors.SizeAll : Cursors.Cross;
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_moveFrom is not null)
        {
            _moveFrom = null;
            _moveOriginal = null;
            _canvas.ReleaseMouseCapture();
            return;
        }
        if (_dragStart is not { } start) return;
        _dragStart = null;
        _canvas.ReleaseMouseCapture();

        var rect = new Rect(start, Clamp(e.GetPosition(_canvas)));
        // A click without a real drag is not a selection.
        if (rect.Width < ImageSize.Width / 50 || rect.Height < ImageSize.Height / 50) Selection = Rect.Empty;
        else SetSelectionFromPixels(rect);
    }

    private Rect? SelectionInPixels()
    {
        var size = ImageSize;
        if (size.IsEmpty || Selection.IsEmpty) return null;
        return new Rect(Selection.X * size.Width, Selection.Y * size.Height, Selection.Width * size.Width, Selection.Height * size.Height);
    }

    private void SetSelectionFromPixels(Rect pixels)
    {
        var size = ImageSize;
        Selection = new Rect(pixels.X / size.Width, pixels.Y / size.Height, pixels.Width / size.Width, pixels.Height / size.Height);
    }

    private Point Clamp(Point p)
    {
        var size = ImageSize;
        return new Point(Math.Clamp(p.X, 0, size.Width), Math.Clamp(p.Y, 0, size.Height));
    }

    private void UpdateOverlay()
    {
        var size = ImageSize;
        if (size.IsEmpty || Selection.IsEmpty)
        {
            _frame.Visibility = Visibility.Collapsed;
            _shade.Data = null;
            return;
        }

        var rect = new Rect(Selection.X * size.Width, Selection.Y * size.Height, Selection.Width * size.Width, Selection.Height * size.Height);
        Canvas.SetLeft(_frame, rect.X);
        Canvas.SetTop(_frame, rect.Y);
        _frame.Width = rect.Width;
        _frame.Height = rect.Height;
        _frame.Visibility = Visibility.Visible;

        // Darken everything outside the selection.
        _shade.Data = new GeometryGroup
        {
            FillRule = FillRule.EvenOdd,
            Children = { new RectangleGeometry(new Rect(size)), new RectangleGeometry(rect) }
        };
    }
}
