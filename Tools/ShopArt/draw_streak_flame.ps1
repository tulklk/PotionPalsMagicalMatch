# Daily Magic Streak home button: layered flame sprites for the animated fire (FlameFlicker) + the streak count plate.
#   Streak_Flame_Outer.png  red-orange body with a dark cartoon edge
#   Streak_Flame_Mid.png    orange-yellow tongue
#   Streak_Flame_Core.png   white-hot core
#   Streak_Count_Plate.png  deep purple disc with a gold ring (the streak number sits on it)
#   Streak_Ember.png        soft round spark
# All 256×256 RGBA (ember 64×64). The flame pivot is at its base (x 0.5, y ~0.12) so the layers sway from the bottom.
# usage: powershell -File draw_streak_flame.ps1 [-OutDir <folder>]   (default: Assets/_PotionPals/Art/UI/DailyStreak)
param([string]$OutDir = "")
Add-Type -AssemblyName System.Drawing
if ($OutDir -eq "") { $OutDir = Join-Path $PSScriptRoot "..\..\Assets\_PotionPals\Art\UI\DailyStreak" }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)

function C([string]$hex, [int]$a = 255) { $c = [System.Drawing.ColorTranslator]::FromHtml($hex); return [System.Drawing.Color]::FromArgb($a, $c.R, $c.G, $c.B) }
function Pt([double]$x, [double]$y) { return New-Object System.Drawing.PointF ([single]$x), ([single]$y) }
function Rf([double]$x, [double]$y, [double]$w, [double]$h) { return New-Object System.Drawing.RectangleF ([single]$x), ([single]$y), ([single]$w), ([single]$h) }
function Canvas([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent); return @($bmp, $g)
}
function Save($bmp, [string]$name) { $p = Join-Path $OutDir $name; $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); Write-Output ("wrote " + $p) }

# a flame: round base, body narrowing to a tip that leans slightly right, scaled around the base point (128, 226)
function FlamePath([double]$k, [double]$lean) {
    $bx = 128; $by = 226
    function P([double]$x, [double]$y) { return Pt ($bx + ($x - $bx) * $k) ($by + ($y - $by) * $k) }
    $tipX = 136 + $lean
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddBezier((P $tipX 22), (P 150 70), (P 204 112), (P 196 166))     # right flank
    $p.AddBezier((P 196 166), (P 192 206), (P 160 228), (P 128 228))     # right of the base
    $p.AddBezier((P 128 228), (P 92 228), (P 60 204), (P 62 164))        # left of the base
    $p.AddBezier((P 62 164), (P 64 120), (P 98 104), (P 104 70))         # left flank
    $p.AddBezier((P 104 70), (P 108 52), (P 124 34), (P $tipX 22))       # up to the tip
    $p.CloseFigure(); return $p
}
function Fill-Flame($g, $path, [string]$center, [string]$edge, [double]$cy) {
    $pg = New-Object System.Drawing.Drawing2D.PathGradientBrush $path
    $pg.CenterPoint = Pt 128 $cy; $pg.CenterColor = C $center; $pg.SurroundColors = @(C $edge)
    $pg.FocusScales = New-Object System.Drawing.PointF 0.35, 0.25
    $g.FillPath($pg, $path)
}

# outer body + dark cartoon edge
$bmp, $g = Canvas 256
$outer = FlamePath 1.0 0
$g.DrawPath((New-Object System.Drawing.Pen (C "#8E2410"), 8), $outer)
Fill-Flame $g $outer "#FFB13B" "#EE3E1C" 178
Save $bmp "Streak_Flame_Outer.png"; $g.Dispose(); $bmp.Dispose()

# middle tongue
$bmp, $g = Canvas 256
Fill-Flame $g (FlamePath 0.74 6) "#FFF0A0" "#FFA42A" 190
Save $bmp "Streak_Flame_Mid.png"; $g.Dispose(); $bmp.Dispose()

# white-hot core
$bmp, $g = Canvas 256
Fill-Flame $g (FlamePath 0.46 4) "#FFFFFF" "#FFE27A" 200
Save $bmp "Streak_Flame_Core.png"; $g.Dispose(); $bmp.Dispose()

# count plate: deep purple disc, gold ring, top gloss
$bmp, $g = Canvas 256
$g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#000000" 70)), (Rf 18 24 220 220))
$g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#6E3A0E")), (Rf 14 14 228 228))
$g.FillEllipse((New-Object System.Drawing.Drawing2D.LinearGradientBrush (Rf 20 20 216 216), (C "#FFE58A"), (C "#D9781A"), 90), (Rf 20 20 216 216))
$disc = New-Object System.Drawing.Drawing2D.GraphicsPath; $disc.AddEllipse((Rf 40 40 176 176))
$pg = New-Object System.Drawing.Drawing2D.PathGradientBrush $disc
$pg.CenterPoint = Pt 128 104; $pg.CenterColor = C "#7A3CB8"; $pg.SurroundColors = @(C "#2E0E52")
$g.FillPath($pg, $disc)
$g.FillEllipse((New-Object System.Drawing.Drawing2D.LinearGradientBrush (Rf 64 48 128 64), (C "#FFFFFF" 60), (C "#FFFFFF" 0), 90), (Rf 64 48 128 64))
Save $bmp "Streak_Count_Plate.png"; $g.Dispose(); $bmp.Dispose()

# ember: soft round spark (white centre, fades out)
$bmp, $g = Canvas 64
$e = New-Object System.Drawing.Drawing2D.GraphicsPath; $e.AddEllipse((Rf 4 4 56 56))
$pg = New-Object System.Drawing.Drawing2D.PathGradientBrush $e
$pg.CenterPoint = Pt 32 32; $pg.CenterColor = C "#FFFFFF"; $pg.SurroundColors = @(C "#FFFFFF" 0)
$g.FillPath($pg, $e)
Save $bmp "Streak_Ember.png"; $g.Dispose(); $bmp.Dispose()
