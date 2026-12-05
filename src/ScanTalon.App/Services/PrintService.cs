using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScanTalon.App.Services;

/// <summary>A page to print: its image and how it is turned.</summary>
/// <param name="ImagePath">The scanned image.</param>
/// <param name="Rotation">Clockwise rotation (0, 90, 180, 270).</param>
public sealed record PrintPage(string ImagePath, int Rotation);

/// <summary>Prints pages on a printer the user picks.</summary>
public interface IPrintService
{
    /// <summary>Shows the Windows print dialog and prints the pages, each fitted to the paper.</summary>
    /// <param name="pages">The pages, in order.</param>
    /// <param name="jobName">The name the print queue shows.</param>
    /// <returns>True when the pages were sent to the printer; false when the user cancelled.</returns>
    bool Print(IReadOnlyList<PrintPage> pages, string jobName);
}

/// <summary>Prints with WPF's print dialog, building one page image at a time.</summary>
/// <remarks>
/// Each page is scaled to fit inside the same margin on all four sides, the widest the printer needs,
/// so nothing is cut off whichever way the paper is turned. Pages are built as the printer asks for
/// them and let go afterwards, so a long document does not have to fit in memory at once.
/// </remarks>
internal sealed class PrintService : IPrintService
{
    /// <summary>The widest a page image is decoded: an A4 page at 300 dpi, all a printer can show.</summary>
    private const int MaxDecodeWidth = 2480;

    /// <summary>The margin when the printer does not say what it needs: half an inch.</summary>
    private const double DefaultMargin = 48;

    /// <inheritdoc />
    public bool Print(IReadOnlyList<PrintPage> pages, string jobName)
    {
        var dialog = new PrintDialog { UserPageRangeEnabled = false };
        if (dialog.ShowDialog() != true) return false;

        var size = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
        dialog.PrintDocument(new Paginator(pages, size, Margin(dialog, size)), jobName);
        return true;
    }

    /// <summary>The largest of the printer's four unprintable edges, used on every side.</summary>
    private static double Margin(PrintDialog dialog, Size size)
    {
        var area = dialog.PrintQueue.GetPrintCapabilities(dialog.PrintTicket).PageImageableArea;
        if (area is null) return DefaultMargin;
        // The area may be measured on the paper upright while the page is turned; one even margin works for both.
        var edges = new[]
        {
            area.OriginWidth, area.OriginHeight,
            Math.Max(size.Width, size.Height) - area.OriginWidth - area.ExtentWidth,
            Math.Max(size.Width, size.Height) - area.OriginHeight - area.ExtentHeight
        };
        return Math.Clamp(edges.Where(e => e < Math.Min(size.Width, size.Height) / 4).DefaultIfEmpty(DefaultMargin).Max(), 0, DefaultMargin * 2);
    }

    /// <summary>Hands the printer one page at a time.</summary>
    private sealed class Paginator(IReadOnlyList<PrintPage> pages, Size size, double margin) : DocumentPaginator
    {
        /// <inheritdoc />
        public override bool IsPageCountValid => true;

        /// <inheritdoc />
        public override int PageCount => pages.Count;

        /// <inheritdoc />
        public override Size PageSize { get; set; } = size;

        /// <inheritdoc />
        public override IDocumentPaginatorSource? Source => null;

        /// <inheritdoc />
        public override DocumentPage GetPage(int pageNumber)
        {
            var page = pages[pageNumber];
            var image = new Image
            {
                Source = Load(page.ImagePath),
                Stretch = Stretch.Uniform,
                LayoutTransform = new RotateTransform(page.Rotation)
            };
            var frame = new Grid { Width = PageSize.Width, Height = PageSize.Height, Margin = new Thickness(0) };
            frame.Children.Add(new Border { Padding = new Thickness(margin), Child = image });
            frame.Measure(PageSize);
            frame.Arrange(new Rect(PageSize));
            frame.UpdateLayout();
            return new DocumentPage(frame, PageSize, new Rect(PageSize), new Rect(PageSize));
        }
    }

    /// <summary>Decodes the image at most at printer resolution (never enlarged), without keeping the file open.</summary>
    private static BitmapSource Load(string path)
    {
        // Read through streams that are closed again, so the page's file is never left locked.
        int width;
        using (var header = File.OpenRead(path))
            width = BitmapDecoder.Create(header, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
        using var stream = File.OpenRead(path);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = Math.Min(width, MaxDecodeWidth);
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
