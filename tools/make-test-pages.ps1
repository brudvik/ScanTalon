# Makes the synthetic scanned pages used by the tests (tests/ScanTalon.Tests/Fixtures/pages).
# A4 at 150 dpi, with paper tone and noise like a real scan.
param([string]$OutDir = "$PSScriptRoot\..\tests\ScanTalon.Tests\Fixtures\pages")
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $OutDir | Out-Null

$W = 1240; $H = 1754; $Dpi = 150
$text = @(
    'Skanneren leser denne setningen uten problemer.',
    'Blåbærsyltetøy på brødskiva er godt om morgenen.',
    'Fakturanummer 2026-1204 forfaller til betaling.',
    'Skanneren kobles til over nettverket.',
    'Tekstgjenkjenning gjør PDF-filen søkbar.',
    'Rekkefølgen på sidene kan endres med dra og slipp.',
    'Ærlig talt er dette et ganske vanlig brev.',
    'Med denne linjen blir siden ganske full av tekst.'
)

function New-Page([scriptblock]$draw, [double]$angle = 0, [int]$paper = 246) {
    $bmp = New-Object System.Drawing.Bitmap $W, $H
    $bmp.SetResolution($Dpi, $Dpi)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::FromArgb($paper, $paper, $paper - 2))
    $g.TextRenderingHint = 'AntiAliasGridFit'; $g.SmoothingMode = 'AntiAlias'
    if ($angle -ne 0) {
        $g.TranslateTransform($W / 2, $H / 2); $g.RotateTransform($angle); $g.TranslateTransform(-$W / 2, -$H / 2)
    }
    & $draw $g
    $g.Dispose()
    return $bmp
}

function Add-Noise($bmp, [int]$amount, [int]$specks) {
    $rnd = New-Object System.Random 42
    $rect = New-Object System.Drawing.Rectangle 0, 0, $bmp.Width, $bmp.Height
    $data = $bmp.LockBits($rect, 'ReadWrite', [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $bytes = New-Object byte[] ($data.Stride * $bmp.Height)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length)
    for ($i = 0; $i -lt $bytes.Length; $i += 4) {
        $n = $rnd.Next(-$amount, $amount + 1)
        for ($c = 0; $c -lt 3; $c++) { $bytes[$i + $c] = [byte][Math]::Max(0, [Math]::Min(255, $bytes[$i + $c] + $n)) }
    }
    # Dust: single dark pixels and a few 2x2 dots
    for ($s = 0; $s -lt $specks; $s++) {
        $x = $rnd.Next(10, $bmp.Width - 10); $y = $rnd.Next(10, $bmp.Height - 10); $size = $rnd.Next(1, 3)
        for ($dy = 0; $dy -lt $size; $dy++) { for ($dx = 0; $dx -lt $size; $dx++) {
            $i = ($y + $dy) * $data.Stride + ($x + $dx) * 4
            for ($c = 0; $c -lt 3; $c++) { $bytes[$i + $c] = 60 }
        } }
    }
    [System.Runtime.InteropServices.Marshal]::Copy($bytes, 0, $data.Scan0, $bytes.Length)
    $bmp.UnlockBits($data)
}

function Save-Jpeg($bmp, $name) {
    $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $params = New-Object System.Drawing.Imaging.EncoderParameters 1
    $params.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 85L
    $bmp.Save((Join-Path $OutDir $name), $codec, $params)
    $bmp.Dispose()
    "  $name"
}

$ink = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(30, 30, 35))
$body = New-Object System.Drawing.Font 'Arial', 12, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Point)
$title = New-Object System.Drawing.Font 'Arial', 20, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Point)

$drawText = {
    param($g)
    $g.DrawString('Testdokument for ScanTalon', $title, $ink, 150, 160)
    $y = 280
    foreach ($round in 1..3) { foreach ($line in $text) { $g.DrawString($line, $body, $ink, 150, $y); $y += 42 }; $y += 30 }
}

"Writing to $OutDir"
$p = New-Page $drawText;        Add-Noise $p 4 40; Save-Jpeg $p 'text.jpg'
$p = New-Page $drawText 3;      Add-Noise $p 4 40; Save-Jpeg $p 'text-skewed-3.jpg'
$p = New-Page $drawText -1.5;   Add-Noise $p 4 40; Save-Jpeg $p 'text-skewed-minus-1.5.jpg'
$p = New-Page { param($g) $g.DrawString('Med vennlig hilsen', $body, $ink, 150, 1400) }; Add-Noise $p 4 40; Save-Jpeg $p 'one-line.jpg'

# Back side of a printed sheet: faint mirrored show-through, dust and noise
$showThrough = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(222, 222, 222))
$p = New-Page {
    param($g)
    $g.TranslateTransform($W, 0); $g.ScaleTransform(-1, 1)
    $g.DrawString('Testdokument for ScanTalon', $title, $showThrough, 150, 160)
    $y = 280; foreach ($line in $text) { $g.DrawString($line, $body, $showThrough, 150, $y); $y += 42 }
}
Add-Noise $p 5 120; Save-Jpeg $p 'blank-show-through.jpg'
