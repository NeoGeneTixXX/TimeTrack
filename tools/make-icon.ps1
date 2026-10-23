# Erzeugt Assets\TimeTrack.ico (Multi-Size, PNG-komprimiert) per System.Drawing.
# Aufruf: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'Assets\TimeTrack.ico'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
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
    $bmp = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $k = $s / 64.0
    # kleine Größen: etwas dickere Linien, damit es im Tray lesbar bleibt
    $sw = if ($s -le 20) { 6.5 } elseif ($s -le 32) { 5.5 } else { 5.0 }

    $tile = New-RoundRect (1 * $k) (1 * $k) (62 * $k) (62 * $k) (14 * $k)
    $teal = [System.Drawing.ColorTranslator]::FromHtml('#0E8A7B')
    $tealDark = [System.Drawing.ColorTranslator]::FromHtml('#0A6F63')
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.PointF(0, $s)), $teal, $tealDark)
    $g.FillPath($brush, $tile)

    $white = [System.Drawing.Color]::White
    $amber = [System.Drawing.ColorTranslator]::FromHtml('#FFC857')

    # Krone der Stoppuhr
    $crown = New-RoundRect (26 * $k) (6 * $k) (12 * $k) (7 * $k) (2.5 * $k)
    $g.FillPath((New-Object System.Drawing.SolidBrush($white)), $crown)
    if ($s -ge 32) {
        $nub = New-RoundRect (46 * $k) (14 * $k) (7 * $k) (7 * $k) (2 * $k)
        $m = New-Object System.Drawing.Drawing2D.Matrix
        $m.RotateAt(45, (New-Object System.Drawing.PointF((49.5 * $k), (17.5 * $k))))
        $nub.Transform($m)
        $g.FillPath((New-Object System.Drawing.SolidBrush($white)), $nub)
    }

    # Ziffernblatt
    $pen = New-Object System.Drawing.Pen($white, ($sw * $k))
    $g.DrawEllipse($pen, (14 * $k), (18 * $k), (36 * $k), (36 * $k))

    # Zeiger
    $cap = [System.Drawing.Drawing2D.LineCap]::Round
    $hand = New-Object System.Drawing.Pen($white, ($sw * $k)); $hand.StartCap = $cap; $hand.EndCap = $cap
    $g.DrawLine($hand, (32 * $k), (36 * $k), (32 * $k), (25 * $k))
    $hand2 = New-Object System.Drawing.Pen($amber, ($sw * $k)); $hand2.StartCap = $cap; $hand2.EndCap = $cap
    $g.DrawLine($hand2, (32 * $k), (36 * $k), (40.5 * $k), (41 * $k))
    $g.FillEllipse((New-Object System.Drawing.SolidBrush($white)), (29.5 * $k), (33.5 * $k), (5 * $k), (5 * $k))

    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    if ($s -eq 256) { $b.Save((Join-Path $root 'Assets\TimeTrack-256.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $b.Dispose()
}

$fs = [System.IO.File]::Create($out)
$w = New-Object System.IO.BinaryWriter($fs)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Close()
Write-Host "Icon geschrieben: $out"
