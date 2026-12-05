using PdfSharp.Fonts;

namespace ScanTalon.Infrastructure.Pdf;

/// <summary>Sets up PDFsharp's fonts once, for every class that writes PDFs.</summary>
/// <remarks>
/// The PDFsharp Core build has no fonts of its own and is told to use the ones Windows has. That switch
/// may only be set once per process, before any font is used, so every PDF writer calls
/// <see cref="EnsureReady"/> instead of setting it itself.
/// </remarks>
internal static class PdfFonts
{
    private static readonly Lock Gate = new();
    private static bool _ready;

    /// <summary>Makes Windows' fonts available to PDFsharp; does nothing after the first call.</summary>
    public static void EnsureReady()
    {
        lock (Gate)
        {
            if (_ready) return;
            GlobalFontSettings.UseWindowsFontsUnderWindows = true;
            _ready = true;
        }
    }
}
