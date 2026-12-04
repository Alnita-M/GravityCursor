# 生成 GravityCursor 的应用图标：蓝色球体 + 白色向下箭头（表示重力）
# 输出多尺寸 ICO（16/32/48/64/128/256），供 <ApplicationIcon> 使用。

Add-Type -AssemblyName System.Drawing

$out = Join-Path $PSScriptRoot "app.ico"
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngs = @()

foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [math]::Max(1, [int]($s * 0.06))
    $d = $s - 2 * $pad
    $x = $pad
    $y = [int]($pad * 1.1)

    # 球体
    $blue = [System.Drawing.Color]::FromArgb(255, 30, 144, 255)
    $dark = [System.Drawing.Color]::FromArgb(255, 12, 96, 200)
    $brushDark = New-Object System.Drawing.SolidBrush($dark)
    $g.FillEllipse($brushDark, $x, $y, $d, $d)
    $brush = New-Object System.Drawing.SolidBrush($blue)
    $inset = [math]::Max(0, [int]($d * 0.03))
    $g.FillEllipse($brush, $x + $inset, $y + $inset, $d - 2 * $inset, $d - 2 * $inset)

    # 高光
    $hl = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(70, 255, 255, 255))
    $g.FillEllipse($hl, $x + $d * 0.18, $y + $d * 0.14, $d * 0.36, $d * 0.30)

    # 白色向下箭头
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $cx = $x + $d / 2.0
    $top = $y + $d * 0.24
    $shaftW = $d * 0.13
    $shaftBottom = $y + $d * 0.55
    $headW = $d * 0.42
    $tipY = $y + $d * 0.78

    $g.FillRectangle($white, [single]($cx - $shaftW / 2), [single]$top, [single]$shaftW, [single]($shaftBottom - $top))
    $pts = @(
        (New-Object System.Drawing.PointF([single]($cx - $headW / 2), [single]$shaftBottom)),
        (New-Object System.Drawing.PointF([single]($cx + $headW / 2), [single]$shaftBottom)),
        (New-Object System.Drawing.PointF([single]$cx, [single]$tipY))
    )
    $g.FillPolygon($white, $pts)

    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    $bmp.Dispose()
    $ms.Dispose()
}

$fs = [System.IO.File]::Create($out)
$bw = New-Object System.IO.BinaryWriter($fs)

# ICONDIR
$bw.Write([UInt16]0)              # reserved
$bw.Write([UInt16]1)              # type = icon
$bw.Write([UInt16]$sizes.Count)   # count

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $data = $pngs[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([Byte]$dim)          # width
    $bw.Write([Byte]$dim)          # height
    $bw.Write([Byte]0)             # color count
    $bw.Write([Byte]0)             # reserved
    $bw.Write([UInt16]1)           # planes
    $bw.Write([UInt16]32)          # bpp
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}

foreach ($data in $pngs) { $bw.Write($data) }

$bw.Flush()
$bw.Close()
$fs.Close()

Write-Output ("wrote " + $out + "  " + (Get-Item $out).Length + " bytes")
