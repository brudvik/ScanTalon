using ScanTalon.Application.Scanning;
using ScanTalon.Application.Scanning.Commands;
using ScanTalon.Domain.Scanning;

namespace ScanTalon.Tests.Application;

public class PreviewAreaTests
{
    /// <summary>A minimal JPEG header: SOI, an APP0 segment, then SOF0 with the frame size.</summary>
    private static byte[] JpegHeader(int width, int height) =>
    [
        0xFF, 0xD8,
        0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00,
        0xFF, 0xC0, 0x00, 0x0B, 0x08,
        (byte)(height >> 8), (byte)height,
        (byte)(width >> 8), (byte)width,
        0x01, 0x01, 0x11, 0x00,
        0xFF, 0xDA
    ];

    [Fact]
    public void Reads_the_size_from_a_jpeg_header()
    {
        Assert.True(JpegSize.TryRead(JpegHeader(637, 1050), out var width, out var height));
        Assert.Equal(637, width);
        Assert.Equal(1050, height);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDA, 0, 2, 0, 0, 0, 0, 0, 0 })]
    public void Rejects_what_is_not_a_readable_jpeg(byte[] data) => Assert.False(JpegSize.TryRead(data, out _, out _));

    [Fact]
    public void Full_image_keeps_the_requested_area()
    {
        var requested = new ScanRegion(0, 0, 2550, 4200);

        var area = ScanPreviewHandler.ActualArea(JpegHeader(637, 1050), requested, 75);

        Assert.Equal(new ScanRegion(0, 0, 2548, 4200), area);
    }

    [Fact]
    public void Shorter_image_than_asked_for_shrinks_the_area()
    {
        // Asked for 14 inches of glass, got A4 height (297 mm ≈ 877 px at 75 dpi).
        var area = ScanPreviewHandler.ActualArea(JpegHeader(637, 877), new ScanRegion(0, 0, 2550, 4200), 75);

        Assert.Equal(3508, area.Height);
    }

    [Fact]
    public void Unreadable_image_falls_back_to_the_requested_area()
    {
        var requested = new ScanRegion(0, 0, 2550, 4200);

        Assert.Equal(requested, ScanPreviewHandler.ActualArea([1, 2, 3], requested, 75));
    }
}
