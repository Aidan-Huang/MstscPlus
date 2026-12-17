param(
    [string]$OutPath = (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'app.ico')
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath {
    param([float]$X, [float]$Y, [float]$W, [float]$H, [float]$R)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2.0
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Render-IconPngBytes {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.Clear([System.Drawing.Color]::Transparent)

        $s = [float]$Size
        $pad = [Math]::Max(1.0, $s * 0.04)
        $bgW = $s - $pad * 2.0
        $bgR = $bgW * 0.22

        $bgPath = New-RoundedRectPath -X $pad -Y $pad -W $bgW -H $bgW -R $bgR
        try {
            $bgRect = New-Object System.Drawing.RectangleF $pad, $pad, $bgW, $bgW
            $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
                $bgRect,
                [System.Drawing.Color]::FromArgb(255, 18, 62, 120),
                [System.Drawing.Color]::FromArgb(255, 47, 164, 240),
                45.0
            )
            try {
                $cb = New-Object System.Drawing.Drawing2D.ColorBlend 3
                $cb.Colors = @(
                    [System.Drawing.Color]::FromArgb(255, 18, 62, 120),
                    [System.Drawing.Color]::FromArgb(255, 30, 106, 199),
                    [System.Drawing.Color]::FromArgb(255, 47, 164, 240)
                )
                $cb.Positions = @(0.0, 0.52, 1.0)
                $grad.InterpolationColors = $cb
                $g.FillPath($grad, $bgPath)
            } finally {
                $grad.Dispose()
            }

            # Subtle top highlight sheen
            $sheenPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(75, 255, 255, 255), [Math]::Max(1.0, $s * 0.025))
            try {
                $g.DrawPath($sheenPen, $bgPath)
            } finally {
                $sheenPen.Dispose()
            }
        } finally {
            $bgPath.Dispose()
        }

        # Monitor frame
        $monX = $s * 0.17
        $monY = $s * 0.21
        $monW = $s * 0.66
        $monH = $s * 0.45
        $monR = [Math]::Max(1.5, $s * 0.06)
        $monStroke = [Math]::Max(1.4, $s * 0.068)

        $monPath = New-RoundedRectPath -X $monX -Y $monY -W $monW -H $monH -R $monR
        try {
            $scrBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(55, 8, 28, 60))
            try {
                $g.FillPath($scrBrush, $monPath)
            } finally {
                $scrBrush.Dispose()
            }

            $monPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $monStroke)
            try {
                $monPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
                $g.DrawPath($monPen, $monPath)
            } finally {
                $monPen.Dispose()
            }
        } finally {
            $monPath.Dispose()
        }

        # Monitor stand & base
        $standPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [Math]::Max(1.3, $s * 0.062))
        $standPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $standPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        try {
            $cx = $s * 0.50
            $g.DrawLine($standPen, $cx, $monY + $monH + $monStroke * 0.35, $cx, $s * 0.77)
            $g.DrawLine($standPen, $s * 0.34, $s * 0.78, $s * 0.66, $s * 0.78)
        } finally {
            $standPen.Dispose()
        }

        # Diagonal auto-resize arrows inside screen (bottom-left <-> top-right)
        $arrStroke = [Math]::Max(1.2, $s * 0.055)
        $arrPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(245, 224, 244, 255), $arrStroke)
        $arrPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $arrPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $arrPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        try {
            $x1 = $monX + $monW * 0.25
            $y1 = $monY + $monH * 0.72
            $x2 = $monX + $monW * 0.75
            $y2 = $monY + $monH * 0.28
            $g.DrawLine($arrPen, $x1, $y1, $x2, $y2)

            $head = $s * 0.085
            # Top-right arrow head
            $g.DrawLine($arrPen, $x2, $y2, $x2 - $head, $y2)
            $g.DrawLine($arrPen, $x2, $y2, $x2, $y2 + $head)
            # Bottom-left arrow head
            $g.DrawLine($arrPen, $x1, $y1, $x1 + $head, $y1)
            $g.DrawLine($arrPen, $x1, $y1, $x1, $y1 - $head)
        } finally {
            $arrPen.Dispose()
        }

        # Plus accent badge at top-right corner of background
        $badgeR = $s * 0.145
        $badgeCx = $s * 0.78
        $badgeCy = $s * 0.22
        $badgeBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 24, 206, 168))
        $badgeBorder = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [Math]::Max(1.0, $s * 0.032))
        try {
            $g.FillEllipse($badgeBrush, $badgeCx - $badgeR, $badgeCy - $badgeR, $badgeR * 2.0, $badgeR * 2.0)
            $g.DrawEllipse($badgeBorder, $badgeCx - $badgeR, $badgeCy - $badgeR, $badgeR * 2.0, $badgeR * 2.0)
        } finally {
            $badgeBrush.Dispose()
            $badgeBorder.Dispose()
        }

        $plusPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [Math]::Max(1.2, $s * 0.052))
        $plusPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $plusPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        try {
            $pArm = $badgeR * 0.50
            $g.DrawLine($plusPen, $badgeCx - $pArm, $badgeCy, $badgeCx + $pArm, $badgeCy)
            $g.DrawLine($plusPen, $badgeCx, $badgeCy - $pArm, $badgeCx, $badgeCy + $pArm)
        } finally {
            $plusPen.Dispose()
        }

        $ms = New-Object System.IO.MemoryStream
        try {
            $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
            $bytes = $ms.ToArray()
            return ,$bytes
        } finally {
            $ms.Dispose()
        }
    } finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$frames = @()
foreach ($sz in $sizes) {
    $png = Render-IconPngBytes -Size $sz
    $frames += @{ Size = $sz; Data = $png }
}

$outDir = Split-Path -Parent $OutPath
if ($outDir -and -not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$fs = [System.IO.File]::Open($OutPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$bw = New-Object System.IO.BinaryWriter($fs)
try {
    # ICONDIR
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$frames.Count)

    $offset = 6 + 16 * $frames.Count
    foreach ($f in $frames) {
        $wByte = if ($f.Size -ge 256) { [byte]0 } else { [byte]$f.Size }
        $bw.Write($wByte)
        $bw.Write($wByte)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]32)
        $bw.Write([uint32]$f.Data.Length)
        $bw.Write([uint32]$offset)
        $offset += $f.Data.Length
    }

    foreach ($f in $frames) {
        [byte[]]$payload = $f.Data
        $bw.Write($payload, 0, $payload.Length)
    }
} finally {
    $bw.Dispose()
    $fs.Dispose()
}

$verifyIcon = New-Object System.Drawing.Icon($OutPath)
$verifyIcon.Dispose()
Write-Host "Generated icon: $OutPath ($((Get-Item $OutPath).Length) bytes, $($frames.Count) frames)"
