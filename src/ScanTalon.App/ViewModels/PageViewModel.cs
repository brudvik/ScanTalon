using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ScanTalon.App.ViewModels;

/// <summary>
/// One page in the page list, with its thumbnail and the large image shown in the middle.
/// </summary>
/// <remarks>
/// Images are decoded on a background thread, because decoding a 600 dpi page takes long enough to
/// make the window stutter, and appear when ready. They are decoded at the size they are shown
/// (<see cref="ThumbnailWidth"/>, <see cref="LargeWidth"/>) rather than at full resolution, which
/// keeps memory low even for long documents. The image path never changes: when a page's image is
/// replaced (straightened), the main view model creates a new <see cref="PageViewModel"/>.
/// </remarks>
public sealed partial class PageViewModel : ObservableObject
{
    /// <summary>Decode width of the thumbnail: sharp at 170 px wide on high-DPI screens.</summary>
    private const int ThumbnailWidth = 220;

    /// <summary>Decode width of the large view: enough for a full-HD-high window.</summary>
    private const int LargeWidth = 1800;

    /// <summary>Set once the large image has been asked for, so it is only loaded once and only when needed.</summary>
    private bool _largeRequested;

    /// <summary>Creates the view model and starts loading the thumbnail.</summary>
    /// <param name="id">The page's id in the document.</param>
    /// <param name="imagePath">The page's image file.</param>
    public PageViewModel(Guid id, string imagePath)
    {
        Id = id;
        ImagePath = imagePath;
        _ = LoadThumbnailAsync();
    }

    /// <summary>The page's id in the document.</summary>
    public Guid Id { get; }

    /// <summary>The image file this view model shows; changes when the page is straightened or cleaned up.</summary>
    public string ImagePath { get; private set; }

    /// <summary>
    /// Shows a new image for the same page (straightened, cleaned up, undone). The view model stays, so
    /// the list keeps its selection, including several selected pages.
    /// </summary>
    /// <param name="imagePath">The page's new image file.</param>
    public void ReplaceImage(string imagePath)
    {
        ImagePath = imagePath;
        _ = LoadThumbnailAsync();
        if (_largeRequested) _ = LoadLargeAsync();
    }

    /// <summary>Small image for the list; null until decoded (or when the file cannot be read).</summary>
    [ObservableProperty]
    public partial BitmapImage? Thumbnail { get; private set; }

    /// <summary>Screen-sized image for the large view. Starts loading the first time it is asked for; until then the thumbnail stands in.</summary>
    public BitmapImage? Large
    {
        get
        {
            if (!_largeRequested)
            {
                _largeRequested = true;
                _ = LoadLargeAsync();
            }
            return field ?? Thumbnail;
        }
        private set => SetProperty(ref field, value);
    }

    /// <summary>Position in the document, from 1.</summary>
    [ObservableProperty]
    public partial int Number { get; set; }

    /// <summary>Clockwise rotation in degrees (0, 90, 180, 270), applied when drawing.</summary>
    [ObservableProperty]
    public partial int Rotation { get; set; }

    /// <summary>
    /// Selected in the page list (Ctrl/Shift-click selects several). Copied from the list's selection
    /// whenever it changes (see PagesPanel), so the view model knows it without asking the list.
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>
    /// Words found by the search on this page, in fractions (0–1) of the page as shown; empty when there
    /// are none. Drawn over the large image (see HighlightLayer).
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<System.Windows.Rect> Highlights { get; set; } = [];

    /// <summary>The words of the hit the search is at, when it is on this page; drawn stronger than the others.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<System.Windows.Rect> CurrentHighlight { get; set; } = [];

    partial void OnThumbnailChanged(BitmapImage? value) => OnPropertyChanged(nameof(Large));

    /// <summary>Loads the thumbnail; a load for an image that was replaced meanwhile is dropped.</summary>
    private async Task LoadThumbnailAsync()
    {
        var path = ImagePath;
        var image = await Task.Run(() => Load(path, ThumbnailWidth));
        if (path == ImagePath) Thumbnail = image;
    }

    /// <summary>Loads the large image; a load for an image that was replaced meanwhile is dropped.</summary>
    private async Task LoadLargeAsync()
    {
        var path = ImagePath;
        var image = await Task.Run(() => Load(path, LargeWidth));
        if (path == ImagePath) Large = image;
    }

    /// <summary>Decodes <paramref name="path"/> at <paramref name="decodeWidth"/> pixels wide; null if it cannot be read.</summary>
    private static BitmapImage? Load(string path, int decodeWidth)
    {
        try
        {
            // Read via a stream with OnLoad so the file is not kept locked (it may be deleted later),
            // and freeze it so it can be handed from the background thread to the UI.
            using var stream = File.OpenRead(path);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = decodeWidth;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
