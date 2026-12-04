using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ScanTalon.App.ViewModels;

public sealed partial class PageViewModel : ObservableObject
{
    private BitmapImage? _large;

    public PageViewModel(Guid id, string imagePath)
    {
        Id = id;
        ImagePath = imagePath;
        Thumbnail = Load(imagePath, 220);
    }

    public Guid Id { get; }

    public string ImagePath { get; }

    public BitmapImage? Thumbnail { get; }

    /// <summary>Screen-sized image for the large view, loaded the first time it is shown.</summary>
    public BitmapImage? Large => _large ??= Load(ImagePath, 1600);

    [ObservableProperty]
    public partial int Number { get; set; }

    [ObservableProperty]
    public partial int Rotation { get; set; }

    private static BitmapImage? Load(string path, int decodeWidth)
    {
        try
        {
            // Read via a stream with OnLoad so the file is not kept locked (it may be deleted later).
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
        catch (Exception ex) when (ex is IOException or NotSupportedException)
        {
            return null;
        }
    }
}
