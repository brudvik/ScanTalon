namespace ScanTalon.Application.Scanning;

/// <summary>Reads the pixel size from a JPEG header without decoding the image.</summary>
/// <remarks>
/// Lives in the application layer, which has no imaging library, and is cheap: only the segment
/// headers before the image data are walked.
/// </remarks>
public static class JpegSize
{
    /// <summary>Finds the frame header (SOF marker) and reads the image's width and height from it.</summary>
    /// <param name="jpeg">The JPEG file contents (at least the headers).</param>
    /// <param name="width">The width in pixels, or 0 when not found.</param>
    /// <param name="height">The height in pixels, or 0 when not found.</param>
    /// <returns>True when a frame header with a non-zero size was found; false for anything that is not a well-formed JPEG.</returns>
    /// <remarks>
    /// A JPEG is a sequence of segments, each <c>FF</c>, a marker byte and (for most markers) a
    /// two-byte big-endian length that includes the length bytes themselves. The frame header is
    /// <c>FF Cx</c>, length, precision (1 byte), height (2 bytes), width (2 bytes).
    /// </remarks>
    public static bool TryRead(ReadOnlySpan<byte> jpeg, out int width, out int height)
    {
        width = height = 0;
        // Every JPEG starts with SOI (FF D8).
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return false;

        var i = 2;
        // i + 9 < Length guarantees the bytes up to i + 8 (the end of a frame header's width) are present.
        while (i + 9 < jpeg.Length)
        {
            if (jpeg[i] != 0xFF) return false;
            var marker = jpeg[i + 1];
            if (marker == 0xFF) { i++; continue; } // fill byte
            var length = (jpeg[i + 2] << 8) | jpeg[i + 3];

            // SOF0–SOF15 carry the frame size, except DHT (C4), JPG (C8) and DAC (CC).
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                height = (jpeg[i + 5] << 8) | jpeg[i + 6];
                width = (jpeg[i + 7] << 8) | jpeg[i + 8];
                return width > 0 && height > 0;
            }
            if (marker == 0xDA) return false; // start of scan: no frame header found
            // Skip the marker (2 bytes) and the segment, whose length counts its own two length bytes.
            i += 2 + length;
        }
        return false;
    }
}
