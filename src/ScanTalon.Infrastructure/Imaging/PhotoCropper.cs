using ScanTalon.Application.Abstractions;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Finds photos on a small copy of the scan (<see cref="PhotoFinder"/>) and cuts them from the full image.</summary>
/// <remarks>
/// Finding works at about 100 dpi for A4, which is quick and plenty to see where a photo lies; cutting
/// uses the full image, so the pictures keep all the detail the scanner delivered.
/// </remarks>
internal sealed class PhotoCropper : IPhotoCropper
{
    /// <summary>Width of the copy the photos are looked for in.</summary>
    private const int FindWidth = 850;

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> CropAsync(string imagePath, int resolution, Func<string> newPath, CancellationToken cancellationToken)
    {
        var small = await WindowsImageCodec.LoadGrayAsync(imagePath, FindWidth, cancellationToken);
        var areas = await Task.Run(() => PhotoFinder.Find(small), cancellationToken);
        if (areas.Count == 0) return [];

        var full = await WindowsImageCodec.LoadBgraAsync(imagePath, null, cancellationToken);
        var factor = (double)full.Width / small.Width;
        var paths = new List<string>(areas.Count);
        foreach (var area in areas)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (pixels, width, height) = await Task.Run(() => ImageRotator.Cut(full.Pixels, full.Width, full.Height, area.Scaled(factor)), cancellationToken);
            var path = newPath();
            await WindowsImageCodec.SaveJpegAsync(new WindowsImageCodec.Bgra(pixels, width, height), resolution, path, cancellationToken);
            paths.Add(path);
        }
        return paths;
    }
}
