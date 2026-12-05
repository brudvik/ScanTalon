using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ScanTalon.Simulator;

/// <summary>
/// Draws the simulated pages: a big page number in seven-segment digits ("F1", "b2" for front and back),
/// a coloured band (blue on fronts, orange on backs) and grey bars that look like lines of text, so the
/// page order of a two-sided scan can be checked at a glance and the pages are not taken for blank.
/// With <c>photos</c>, the glass holds three coloured "photos" on white instead.
/// </summary>
internal static class PageRenderer
{
    /// <summary>The segments a to g of the digits 0–9 and of the letters F and b, as bit masks (a = bit 0).</summary>
    private static readonly Dictionary<char, int> Segments = new()
    {
        ['0'] = 0b0111111, ['1'] = 0b0000110, ['2'] = 0b1011011, ['3'] = 0b1001111, ['4'] = 0b1100110,
        ['5'] = 0b1101101, ['6'] = 0b1111101, ['7'] = 0b0000111, ['8'] = 0b1111111, ['9'] = 0b1101111,
        ['F'] = 0b1110001, ['b'] = 0b1111100,
    };

    /// <summary>Renders one page as JPEG bytes at the job's resolution and region size.</summary>
    /// <param name="settings">The job: resolution, region and colour mode.</param>
    /// <param name="page">One-based number of the page in the job.</param>
    /// <param name="photos">Draw photos instead of a document page (glass jobs only).</param>
    public static byte[] Render(JobSettings settings, int page, bool photos)
    {
        var dpi = Math.Max(settings.Resolution, 50);
        var width = Math.Max(16, settings.Width * dpi / 300);
        var height = Math.Max(16, settings.Height * dpi / 300);
        var canvas = new Canvas(width, height);
        canvas.Fill(0, 0, width, height, (246, 246, 244));

        if (photos && settings.Source == "Platen") DrawPhotos(canvas);
        else DrawDocument(canvas, settings, page);

        if (settings.ColorMode == "Grayscale8") canvas.ToGray();
        return Encode(canvas, dpi);
    }

    /// <summary>A coloured band, the page label in big digits, and lines of "text".</summary>
    private static void DrawDocument(Canvas canvas, JobSettings settings, int page)
    {
        // In a one-pass two-sided job the even pages are backs; the label names the sheet's side and the page.
        var back = settings.Duplex && page % 2 == 0;
        var band = back ? (220, 120, 30) : (40, 90, 200);
        canvas.Fill(0, 0, canvas.Width, canvas.Height / 14, band);

        var label = (back ? "b" : "F") + page;
        var digitHeight = canvas.Height / 5;
        var digitWidth = digitHeight / 2;
        var gap = digitWidth / 3;
        var x = (canvas.Width - label.Length * (digitWidth + gap) + gap) / 2;
        foreach (var c in label)
        {
            DrawSegments(canvas, x, canvas.Height / 7, digitWidth, digitHeight, Segments[c], band);
            x += digitWidth + gap;
        }

        // Lines of "text": dark bars of varied length, as a letter would have.
        var margin = canvas.Width / 10;
        var lineHeight = Math.Max(2, canvas.Height / 150);
        for (int i = 0, y = canvas.Height / 2; y < canvas.Height - margin; i++, y += lineHeight * 3)
        {
            var length = (canvas.Width - 2 * margin) * (60 + (i * 37 % 40)) / 100;
            canvas.Fill(margin, y, length, lineHeight, (40, 40, 40));
        }
    }

    /// <summary>Draws a seven-segment character with its top-left corner at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    private static void DrawSegments(Canvas canvas, int x, int y, int w, int h, int mask, (int, int, int) color)
    {
        var t = Math.Max(2, w / 6);
        var half = h / 2;
        (int X, int Y, int W, int H)[] parts =
        [
            (x, y, w, t), (x + w - t, y, t, half), (x + w - t, y + half, t, half - t / 2), (x, y + h - t, w, t),
            (x, y + half, t, half - t / 2), (x, y, t, half), (x, y + half - t / 2, w, t)
        ];
        for (var i = 0; i < 7; i++)
            if ((mask & (1 << i)) != 0) canvas.Fill(parts[i].X, parts[i].Y, parts[i].W, parts[i].H, color);
    }

    /// <summary>Three "photos" with coloured gradients: one straight, two turned by a few degrees.</summary>
    private static void DrawPhotos(Canvas canvas)
    {
        canvas.Fill(0, 0, canvas.Width, canvas.Height, (252, 252, 252)); // the white lid
        int w = canvas.Width, h = canvas.Height;
        canvas.FillTurned(w * 0.27, h * 0.17, w * 0.36, h * 0.19, 0, (200, 60, 50));
        canvas.FillTurned(w * 0.70, h * 0.45, w * 0.40, h * 0.17, 4, (40, 140, 70));
        canvas.FillTurned(w * 0.35, h * 0.75, w * 0.42, h * 0.20, -6, (50, 80, 190));
    }

    /// <summary>Encodes the canvas as a JPEG with the resolution in its metadata.</summary>
    private static byte[] Encode(Canvas canvas, int dpi)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream).AsTask().GetAwaiter().GetResult();
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)canvas.Width, (uint)canvas.Height, dpi, dpi, canvas.Pixels);
        encoder.FlushAsync().AsTask().GetAwaiter().GetResult();

        var bytes = new byte[stream.Size];
        stream.Seek(0);
        stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None).AsTask().GetAwaiter().GetResult();
        return bytes;
    }
}
