using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ScanTalon.App.ViewModels;

/// <summary>
/// One page in the list. Images are decoded on a background thread (a 600 dpi page takes long enough
/// to make the window stutter) and appear when ready.
/// </summary>
public sealed partial class PageViewModel : ObservableObject
{
    private const int ThumbnailWidth = 220;
    private const int LargeWidth = 1800;

    private bool _largeRequested;

    public PageViewModel(Guid id, string imagePath)
    {
        Id = id;
        ImagePath = imagePath;
        _ = LoadThumbnailAsync();
    }

    public Guid Id { get; }

    public string ImagePath { get; }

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

    [ObservableProperty]
    public partial int Number { get; set; }

    [ObservableProperty]
    public partial int Rotation { get; set; }

    partial void OnThumbnailChanged(BitmapImage? value) => OnPropertyChanged(nameof(Large));

    private async Task LoadThumbnailAsync() => Thumbnail = await Task.Run(() => Load(ImagePath, ThumbnailWidth));

    private async Task LoadLargeAsync() => Large = await Task.Run(() => Load(ImagePath, LargeWidth));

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
