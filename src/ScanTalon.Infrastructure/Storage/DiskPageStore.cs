using ScanTalon.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace ScanTalon.Infrastructure.Storage;

/// <summary>Stores scanned images under %LOCALAPPDATA%\ScanTalon\Pages. Leftovers from earlier runs are removed on start.</summary>
internal sealed class DiskPageStore : IPageStore
{
    private readonly string _folder;
    private readonly ILogger<DiskPageStore> _logger;

    public DiskPageStore(ILogger<DiskPageStore> logger)
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScanTalon", "Pages"), logger)
    {
    }

    internal DiskPageStore(string folder, ILogger<DiskPageStore> logger)
    {
        _folder = folder;
        _logger = logger;
        Directory.CreateDirectory(_folder);
        foreach (var old in Directory.EnumerateFiles(_folder, "*.jpg")) TryDelete(old);
    }

    public async Task<string> SaveAsync(byte[] image, CancellationToken cancellationToken)
    {
        var path = NewPath();
        await File.WriteAllBytesAsync(path, image, cancellationToken);
        return path;
    }

    public string NewPath() => Path.Combine(_folder, $"{Guid.NewGuid():N}.jpg");

    public void Delete(string imagePath)
    {
        // Only ever delete our own files.
        if (Path.GetDirectoryName(Path.GetFullPath(imagePath)) == Path.GetFullPath(_folder)) TryDelete(imagePath);
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException ex)
        {
            // Usually the image is still shown in the UI; it is removed on the next start instead.
            _logger.LogDebug(ex, "Kunne ikke slette {Path}", path);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogDebug(ex, "Kunne ikke slette {Path}", path);
        }
    }
}
