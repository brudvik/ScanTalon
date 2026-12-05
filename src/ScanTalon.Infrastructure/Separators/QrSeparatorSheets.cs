using PdfSharp.Drawing;
using PdfSharp.Pdf;
using ScanTalon.Application.Abstractions;
using ScanTalon.Infrastructure.Imaging;
using ZXing;
using ZXing.Common;

namespace ScanTalon.Infrastructure.Separators;

/// <summary>
/// Separator sheets with a QR code, read and written with ZXing.Net (Apache 2.0).
/// </summary>
/// <remarks>
/// <para>
/// The code holds <see cref="Content"/>, which only this app writes. Looking for that exact text (not just
/// any code) keeps invoices and letters that carry QR codes of their own from splitting the stack.
/// </para>
/// <para>
/// Reading works on a grayscale copy of about 200 dpi for an A4 page: the code is printed large (8 cm),
/// so this is plenty, and it keeps the check fast enough to run on every page of a stack.
/// </para>
/// </remarks>
internal sealed class QrSeparatorSheets : ISeparatorSheets
{
    /// <summary>The text in the separator code; versioned, so another kind of sheet could be added later.</summary>
    internal const string Content = "SCANTALON-SEPARATOR-1";

    /// <summary>Width the page is decoded at for reading: about 200 dpi for A4.</summary>
    private const int ReadWidth = 1700;

    /// <summary>Side of the printed code: 8 cm, large enough to survive a low resolution or a crooked feed.</summary>
    private static readonly double CodeSize = XUnit.FromCentimeter(8).Point;

    /// <inheritdoc />
    public async Task<bool> IsSeparatorAsync(string imagePath, CancellationToken cancellationToken)
    {
        var gray = await WindowsImageCodec.LoadGrayAsync(imagePath, ReadWidth, cancellationToken);
        return await Task.Run(() => Read(gray.Pixels, gray.Width, gray.Height), cancellationToken);
    }

    /// <summary>True when a QR code with <see cref="Content"/> is found in the grayscale pixels.</summary>
    internal static bool Read(byte[] gray, int width, int height)
    {
        var reader = new BarcodeReaderGeneric
        {
            // The sheet may go through the feeder upside down or turned.
            AutoRotate = true,
            Options = new DecodingOptions { TryHarder = true, PossibleFormats = [BarcodeFormat.QR_CODE] }
        };
        var result = reader.Decode(new RGBLuminanceSource(gray, width, height, RGBLuminanceSource.BitmapFormat.Gray8));
        return string.Equals(result?.Text, Content, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public Task WriteAsync(string path, string title, string instructions, CancellationToken cancellationToken) =>
        Task.Run(() => Write(path, title, instructions), cancellationToken);

    /// <summary>An A4 page with the title, the code in the middle and the instructions under it.</summary>
    private static void Write(string path, string title, string instructions)
    {
        Pdf.PdfFonts.EnsureReady();
        using var pdf = new PdfDocument();
        pdf.Info.Title = title;
        pdf.Info.Creator = "ScanTalon";
        var page = pdf.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        using var gfx = XGraphics.FromPdfPage(page);
        var width = page.Width.Point;

        var heading = new XFont("Arial", 28, XFontStyleEx.Bold);
        gfx.DrawString(title, heading, XBrushes.Black, new XRect(0, 90, width, 40), XStringFormats.Center);

        var matrix = new BarcodeWriterGeneric
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new EncodingOptions { Margin = 0, Width = 1, Height = 1 }
        }.Encode(Content);
        var module = CodeSize / matrix.Width;
        var left = (width - CodeSize) / 2;
        const double top = 200;
        for (var y = 0; y < matrix.Height; y++)
        for (var x = 0; x < matrix.Width; x++)
        {
            // Slightly larger squares overlap their neighbours, so no hairline gaps appear when printed.
            if (matrix[x, y]) gfx.DrawRectangle(XBrushes.Black, left + x * module, top + y * module, module + 0.2, module + 0.2);
        }

        var body = new XFont("Arial", 13);
        var formatter = new PdfSharp.Drawing.Layout.XTextFormatter(gfx) { Alignment = PdfSharp.Drawing.Layout.XParagraphAlignment.Center };
        formatter.DrawString(instructions, body, XBrushes.Black, new XRect(70, top + CodeSize + 50, width - 140, 200));

        var temp = path + ".tmp";
        try
        {
            pdf.Save(temp);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}
