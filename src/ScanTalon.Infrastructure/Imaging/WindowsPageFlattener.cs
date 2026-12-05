using ScanTalon.Application.Abstractions;

namespace ScanTalon.Infrastructure.Imaging;

/// <summary>Flattens a curved page at full resolution (see <see cref="TextCurves"/> and <see cref="PageFlattener"/>).</summary>
/// <remarks>
/// <para>
/// Three steps, each on the result of the one before: the lines are made straight (rows move), the text
/// squeezed towards the spine is widened (columns move, see <see cref="PageStretcher"/>), and the shadow
/// along the spine is lifted (see <see cref="ShadowLifter"/>).
/// </para>
/// <para>
/// The text's coordinates are those of the page as shown, after its rotation, so the image is turned the
/// same way first, flattened with its lines across, and turned back: quarter turns lose nothing, and the
/// page keeps its rotation.
/// </para>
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
        var scale = text.ImageWidth > 0 ? (double)w / text.ImageWidth : 1;
        var words = text.Words.Select(x => x with { X = x.X * scale, Y = x.Y * scale, Width = x.Width * scale, Height = x.Height * scale }).ToList();
        var bent = TextCurves.Bend(curves) >= MinBend;
        var profile = PageStretcher.Profile(words, w);
        // Close to the spine the text may be squeezed while the lines hardly bend: either is reason enough.
        if (!bent && profile is null) return (FlattenOutcome.AlreadyFlat, null);

        var flat = bent ? PageFlattener.Flatten(shown, w, h, curves) : shown;
        if (profile is not null) flat = PageStretcher.Stretch(flat, w, h, profile);
        ShadowLifter.Lift(flat, w, h);
        return (FlattenOutcome.Flattened, PageFlattener.QuarterTurn(flat, w, h, 360 - rotation).Pixels);
    }
}
