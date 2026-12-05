using ScanTalon.Application.Abstractions;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Flattens a curved page at full resolution (see <see cref="TextCurves"/> and <see cref="PageFlattener"/>).</summary>
/// <remarks>
/// The text's coordinates are those of the page as shown, after its rotation, so the image is turned the
/// same way first, flattened with its lines across, and turned back: quarter turns lose nothing, and the
/// page keeps its rotation.
/// </remarks>
internal sealed class WindowsPageFlattener : IPageFlattener
{
    /// <summary>At least this many long lines are needed to tell the page's shape.</summary>
    private const int MinLines = 3;

    /// <summary>Lines that bow less than this share of their letter height count as straight.</summary>
    internal const double MinBend = 0.25;

    /// <inheritdoc />
    public async Task<FlattenOutcome> FlattenAsync(string sourcePath, string targetPath, int rotation, RecognizedText text, int resolution, CancellationToken cancellationToken)
    {
        var image = await WindowsImageCodec.LoadBgraAsync(sourcePath, maxWidth: null, cancellationToken);
        var result = await Task.Run(() => Flatten(image.Pixels, image.Width, image.Height, rotation, text), cancellationToken);
        if (result.Outcome != FlattenOutcome.Flattened) return result.Outcome;
        await WindowsImageCodec.SaveJpegAsync(image with { Pixels = result.Pixels! }, resolution, targetPath, cancellationToken);
        return FlattenOutcome.Flattened;
    }

    /// <summary>The flattening itself, on pixels in memory; the pixels are null unless flattened.</summary>
    internal static (FlattenOutcome Outcome, byte[]? Pixels) Flatten(byte[] bgra, int width, int height, int rotation, RecognizedText text)
    {
        var (shown, w, h) = PageFlattener.QuarterTurn(bgra, width, height, rotation);
        var curves = TextCurves.Find(text.Words, text.ImageWidth > 0 ? (double)w / text.ImageWidth : 1, w);
        if (curves.Count < MinLines) return (FlattenOutcome.NotEnoughText, null);
        if (TextCurves.Bend(curves) < MinBend) return (FlattenOutcome.AlreadyFlat, null);
        var flat = PageFlattener.Flatten(shown, w, h, curves);
        return (FlattenOutcome.Flattened, PageFlattener.QuarterTurn(flat, w, h, 360 - rotation).Pixels);
    }
}
