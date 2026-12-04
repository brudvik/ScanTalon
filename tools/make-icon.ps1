<#
.SYNOPSIS
    Draws the ScanTalon app icon (a sheet of paper with a scan beam on a blue tile) and writes it
    as a multi-size .ico and a 256 px .png.

.DESCRIPTION
    The icon is drawn in code with System.Drawing rather than kept only as a binary, so it can be
    changed and regenerated. Every size is drawn separately at its own resolution (not scaled down
    from 256 px), so small sizes stay crisp and can leave out detail. All coordinates are designed on
    a 256 x 256 grid and multiplied by the unit $u = size / 256.

    The result is used as src/ScanTalon.App/Assets/app.ico.

.PARAMETER OutIco
    Path of the .ico file to write (sizes 256, 64, 48, 32, 24 and 16 px).

.PARAMETER OutPng
    Path of the 256 px .png to write, e.g. for the README or a store listing.

.EXAMPLE
    .\tools\make-icon.ps1 -OutIco src\ScanTalon.App\Assets\app.ico -OutPng app.png
#>
param([string]$OutIco, [string]$OutPng)
Add-Type -AssemblyName System.Drawing

# A rectangle with rounded corners of radius $r: four quarter arcs, clockwise from the top-left corner.
function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

# Draws the icon at $s x $s pixels on a transparent background and returns the bitmap (caller disposes it).
function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([System.Drawing.Color]::Transparent)
    # One unit of the 256 x 256 design grid, in pixels at this size.
    $u = $s / 256.0

    # Background tile: rounded square with a diagonal blue gradient (light top-left to dark bottom-right)
    $bg = New-RoundedPath (8*$u) (8*$u) (240*$u) (240*$u) (52*$u)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $s, $s), ([System.Drawing.Color]::FromArgb(255, 0x2B, 0x88, 0xD8)), ([System.Drawing.Color]::FromArgb(255, 0x00, 0x4E, 0x9A))
    $g.FillPath($grad, $bg)

    # Sheet of paper with a folded (dog-eared) top-right corner: the outline cuts the corner off,
    # then a light-blue triangle fills the fold
    $px = 70*$u; $py = 46*$u; $pw = 116*$u; $ph = 150*$u; $fold = 34*$u
    $paper = New-Object System.Drawing.Drawing2D.GraphicsPath
    $paper.AddLines([System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF $px, $py),
        (New-Object System.Drawing.PointF ($px + $pw - $fold), $py),
        (New-Object System.Drawing.PointF ($px + $pw), ($py + $fold)),
        (New-Object System.Drawing.PointF ($px + $pw), ($py + $ph)),
        (New-Object System.Drawing.PointF $px, ($py + $ph))))
    $paper.CloseFigure()
    $g.FillPath([System.Drawing.Brushes]::White, $paper)
    $foldBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xBF, 0xD9, 0xF2))
    $g.FillPolygon($foldBrush, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ($px + $pw - $fold), $py),
        (New-Object System.Drawing.PointF ($px + $pw - $fold), ($py + $fold)),
        (New-Object System.Drawing.PointF ($px + $pw), ($py + $fold))))

    # Text lines (left out at tiny sizes, where they would only blur into grey); the last line is shorter
    if ($s -ge 32) {
        $line = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xA8, 0xC4, 0xE0))
        foreach ($i in 0..3) {
            $lw = if ($i -eq 3) { 50 } else { 80 }
            $g.FillRectangle($line, $px + 18*$u, $py + (52 + $i * 22)*$u, $lw*$u, 9*$u)
        }
    }

    # Scan beam across the sheet: a wide translucent glow under a narrow bright bar
    $beamY = 118*$u
    $glow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(90, 0x60, 0xE0, 0xFF))
    $g.FillRectangle($glow, 40*$u, $beamY - 14*$u, 176*$u, 28*$u)
    $beam = New-RoundedPath (40*$u) ($beamY - 5*$u) (176*$u) (10*$u) (5*$u)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x4C, 0xF0, 0xFF))), $beam)

    $g.Dispose()
    return $bmp
}

# The sizes Windows asks for in Explorer, the taskbar, title bars and Alt+Tab.
$sizes = 256, 64, 48, 32, 24, 16
# PNG-encode every size; the 256 px one is also written to $OutPng.
$pngs = foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($s -eq 256) { $b.Save($OutPng, [System.Drawing.Imaging.ImageFormat]::Png) }
    $b.Dispose()
    # The leading comma keeps the byte array as one item instead of letting PowerShell unroll it.
    , $ms.ToArray()
}

# ICO container with PNG-compressed entries (supported since Windows Vista). Layout, little-endian:
#   ICONDIR (6 bytes):        reserved = 0, type = 1 (icon), number of images
#   ICONDIRENTRY (16 bytes) per image: width, height, colour count, reserved, planes, bits per pixel,
#                             size of the image data, offset of the image data from the start of the file
#   then the PNG data of every image, in the same order.
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
# The first image starts right after the header and the directory.
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    # Width and height are single bytes, so 256 is written as 0.
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $w.Write($png) }
[System.IO.File]::WriteAllBytes($OutIco, $out.ToArray())
"Wrote $OutIco ($($out.Length) bytes)"
