param([string]$OutIco, [string]$OutPng)
Add-Type -AssemblyName System.Drawing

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

function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([System.Drawing.Color]::Transparent)
    $u = $s / 256.0

    # Background tile: blue gradient
    $bg = New-RoundedPath (8*$u) (8*$u) (240*$u) (240*$u) (52*$u)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $s, $s), ([System.Drawing.Color]::FromArgb(255, 0x2B, 0x88, 0xD8)), ([System.Drawing.Color]::FromArgb(255, 0x00, 0x4E, 0x9A))
    $g.FillPath($grad, $bg)

    # Sheet of paper with a folded corner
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

    # Text lines (left out at tiny sizes)
    if ($s -ge 32) {
        $line = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xA8, 0xC4, 0xE0))
        foreach ($i in 0..3) {
            $lw = if ($i -eq 3) { 50 } else { 80 }
            $g.FillRectangle($line, $px + 18*$u, $py + (52 + $i * 22)*$u, $lw*$u, 9*$u)
        }
    }

    # Scan beam across the sheet
    $beamY = 118*$u
    $glow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(90, 0x60, 0xE0, 0xFF))
    $g.FillRectangle($glow, 40*$u, $beamY - 14*$u, 176*$u, 28*$u)
    $beam = New-RoundedPath (40*$u) ($beamY - 5*$u) (176*$u) (10*$u) (5*$u)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x4C, 0xF0, 0xFF))), $beam)

    $g.Dispose()
    return $bmp
}

$sizes = 256, 64, 48, 32, 24, 16
$pngs = foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($s -eq 256) { $b.Save($OutPng, [System.Drawing.Imaging.ImageFormat]::Png) }
    $b.Dispose()
    , $ms.ToArray()
}

# ICO container with PNG-compressed entries (supported since Windows Vista)
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $w.Write($png) }
[System.IO.File]::WriteAllBytes($OutIco, $out.ToArray())
"Wrote $OutIco ($($out.Length) bytes)"
