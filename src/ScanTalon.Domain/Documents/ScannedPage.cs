namespace ScanTalon.Domain.Documents;

/// <summary>One scanned image. The image bytes live in a page store; the page only references them.</summary>
public sealed class ScannedPage
{
    public ScannedPage(Guid id, string imagePath, int resolution, int rotation = 0)
    {
        if (resolution <= 0) throw new ArgumentOutOfRangeException(nameof(resolution));
        Id = id;
        ImagePath = imagePath;
        Resolution = resolution;
        Rotation = Normalize(rotation);
    }

    public Guid Id { get; }
    public string ImagePath { get; private set; }
    public int Resolution { get; }

    /// <summary>Points the page at a new image (e.g. straightened). Returns the old image so it can be deleted.</summary>
    public string ReplaceImage(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) throw new ArgumentException("Mangler bilde.", nameof(imagePath));
        var old = ImagePath;
        ImagePath = imagePath;
        return old;
    }

    /// <summary>Clockwise rotation in degrees: 0, 90, 180 or 270.</summary>
    public int Rotation { get; private set; }

    public void Rotate(int degrees) => Rotation = Normalize(Rotation + degrees);

    private static int Normalize(int degrees)
    {
        if (degrees % 90 != 0) throw new DomainException("Sider kan bare roteres i steg på 90°.");
        return ((degrees % 360) + 360) % 360;
    }
}
