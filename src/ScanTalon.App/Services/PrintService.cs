using System.Printing;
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

/// <summary>Prints with WPF's print dialog and a fixed document of page images.</summary>
/// <remarks>
/// Each page is scaled to fit the printable area and keeps its proportions, so nothing is cut off at
/// the printer's margins. Images are decoded at most at 300 dpi for A4, which is what a printer can
/// render, so a long document does not take gigabytes of memory.
/// </remarks>
internal sealed class PrintService : IPrintService
{
    /// <summary>The widest decoded image: an A4 page at 300 dpi.</summary>
    private const int MaxDecodeWidth = 2480;

    /// <inheritdoc />
    public bool Print(IReadOnlyList<PrintPage> pages, string jobName)
    {
        var dialog = new PrintDialog { UserPageRangeEnabled = false };
        if (dialog.ShowDialog() != true) return false;

        var area = dialog.PrintQueue.GetPrintCapabilities(dialog.PrintTicket).PageImageableArea;
        var pageSize = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
        var margin = area is null ? new Thickness(48) : new Thickness(area.OriginWidth, area.OriginHeight,
            Math.Max(0, pageSize.Width - area.OriginWidth - area.ExtentWidth), Math.Max(0, pageSize.Height - area.OriginHeight - area.ExtentHeight));

        var document = new FixedDocument();
        document.DocumentPaginator.PageSize = pageSize;
        foreach (var page in pages)
        {
            var fixedPage = new FixedPage { Width = pageSize.Width, Height = pageSize.Height };
            var image = new Image
            {
                Source = Load(page.ImagePath),
                Stretch = Stretch.Uniform,
                LayoutTransform = new RotateTransform(page.Rotation),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var frame = new Grid
            {
                Width = pageSize.Width - margin.Left - margin.Right,
                Height = pageSize.Height - margin.Top - margin.Bottom,
                Children = { image }
            };
            FixedPage.SetLeft(frame, margin.Left);
            FixedPage.SetTop(frame, margin.Top);
            fixedPage.Children.Add(frame);
            document.Pages.Add(new PageContent { Child = fixedPage });
        }
        dialog.PrintDocument(document.DocumentPaginator, jobName);
        return true;
    }

    /// <summary>Decodes the image once, scaled down to printer resolution, without keeping the file open.</summary>
    private static BitmapImage Load(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = MaxDecodeWidth;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image;
    }
}
