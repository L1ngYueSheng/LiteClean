$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$outDir = Join-Path (Split-Path $PSScriptRoot -Parent) "assets"
if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}
$outIco = Join-Path $outDir "app.ico"

function New-IconBitmap {
    param([int]$Size)
    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        [float]$pad = $Size * 0.06
        [float]$d = $Size - $pad * 2.0
        $rect = New-Object System.Drawing.RectangleF($pad, $pad, $d, $d)
        [float]$radius = $Size * 0.24
        [float]$arcD = $radius * 2.0

        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddArc($rect.X, $rect.Y, $arcD, $arcD, 180, 90)
        $path.AddArc($rect.Right - $arcD, $rect.Y, $arcD, $arcD, 270, 90)
        $path.AddArc($rect.Right - $arcD, $rect.Bottom - $arcD, $arcD, $arcD, 0, 90)
        $path.AddArc($rect.X, $rect.Bottom - $arcD, $arcD, $arcD, 90, 90)
        $path.CloseFigure()

        $c1 = [System.Drawing.Color]::FromArgb(16, 148, 128)
        $c2 = [System.Drawing.Color]::FromArgb(14, 108, 178)
        $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $c1, $c2, [float]45.0)
        try {
            $g.FillPath($bgBrush, $path)
        }
        finally {
            $bgBrush.Dispose()
            $path.Dispose()
        }

        [float]$cx = $Size * 0.50
        [float]$cy = $Size * 0.50
        [float]$rOuter = $Size * 0.29
        [float]$rInner = $Size * 0.095
        $star = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF($cx, ($cy - $rOuter))),
            (New-Object System.Drawing.PointF(($cx + $rInner), ($cy - $rInner))),
            (New-Object System.Drawing.PointF(($cx + $rOuter), $cy)),
            (New-Object System.Drawing.PointF(($cx + $rInner), ($cy + $rInner))),
            (New-Object System.Drawing.PointF($cx, ($cy + $rOuter))),
            (New-Object System.Drawing.PointF(($cx - $rInner), ($cy + $rInner))),
            (New-Object System.Drawing.PointF(($cx - $rOuter), $cy)),
            (New-Object System.Drawing.PointF(($cx - $rInner), ($cy - $rInner)))
        )

        $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
        try {
            $g.FillPolygon($whiteBrush, $star)
            [float]$dotR = $Size * 0.06
            $g.FillEllipse($whiteBrush, ($Size * 0.70 - $dotR), ($Size * 0.26 - $dotR), ($dotR * 2.0), ($dotR * 2.0))
        }
        finally {
            $whiteBrush.Dispose()
        }
    }
    finally {
        $g.Dispose()
    }
    return $bmp
}

function ConvertTo-DibFrame {
    param([System.Drawing.Bitmap]$Bmp)
    $w = $Bmp.Width
    $h = $Bmp.Height
    $rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
    $bmpData = $Bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $stride = $bmpData.Stride
        $raw = New-Object byte[] ($stride * $h)
        [System.Runtime.InteropServices.Marshal]::Copy($bmpData.Scan0, $raw, 0, $raw.Length)
    }
    finally {
        $Bmp.UnlockBits($bmpData)
    }

    $andStride = [int]([Math]::Floor(($w + 31) / 32) * 4)
    $andSize = $andStride * $h
    $xorSize = $w * $h * 4

    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)

    # BITMAPINFOHEADER (40 bytes)
    $bw.Write([int]40)
    $bw.Write([int]$w)
    $bw.Write([int]($h * 2))
    $bw.Write([int16]1)
    $bw.Write([int16]32)
    $bw.Write([int]0)
    $bw.Write([int]($xorSize + $andSize))
    $bw.Write([int]0)
    $bw.Write([int]0)
    $bw.Write([int]0)
    $bw.Write([int]0)

    # Bottom-up 32bpp BGRA pixel rows
    $andBytes = New-Object byte[] $andSize
    for ($y = $h - 1; $y -ge 0; $y--) {
        $srcRow = $y * $stride
        $bw.Write($raw, $srcRow, $w * 4)

        $andRow = ($h - 1 - $y) * $andStride
        for ($x = 0; $x -lt $w; $x++) {
            $alpha = $raw[$srcRow + $x * 4 + 3]
            if ($alpha -lt 128) {
                $byteIdx = $andRow + [int][Math]::Floor($x / 8)
                $bit = 7 - ($x % 8)
                $andBytes[$byteIdx] = $andBytes[$byteIdx] -bor (1 -shl $bit)
            }
        }
    }

    $bw.Write($andBytes)
    $bw.Flush()
    return ,$ms.ToArray()
}

$sizes = @(16, 24, 32, 48, 64, 256)
$frames = @()

foreach ($sz in $sizes) {
    $bmp = New-IconBitmap -Size $sz
    try {
        if ($sz -eq 256) {
            $pngMs = New-Object System.IO.MemoryStream
            $bmp.Save($pngMs, [System.Drawing.Imaging.ImageFormat]::Png)
            $data = $pngMs.ToArray()
            $pngMs.Dispose()
        } else {
            $data = ConvertTo-DibFrame -Bmp $bmp
        }
        $frames += [PSCustomObject]@{
            Size = $sz
            Data = $data
        }
    }
    finally {
        $bmp.Dispose()
    }
}

$fs = [System.IO.File]::Create($outIco)
$writer = New-Object System.IO.BinaryWriter($fs)
try {
    # ICONDIR header
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)

    $offset = 6 + (16 * $frames.Count)
    foreach ($frame in $frames) {
        $dim = if ($frame.Size -ge 256) { [byte]0 } else { [byte]$frame.Size }
        $writer.Write($dim)
        $writer.Write($dim)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Data.Length)
        $writer.Write([uint32]$offset)
        $offset += $frame.Data.Length
    }

    foreach ($frame in $frames) {
        $writer.Write($frame.Data)
    }
    $writer.Flush()
}
finally {
    $writer.Dispose()
    $fs.Dispose()
}

$icoInfo = Get-Item $outIco
Write-Host ("Generated icon: {0} ({1:N2} KB)" -f $icoInfo.FullName, ($icoInfo.Length / 1024.0))
