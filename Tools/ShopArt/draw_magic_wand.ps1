# Magic Booster wand (Magic Wand â€“ Triple Summoning Spell), in the style of the Magic booster icon:
#   Magic_Wand_Handle.png   128Ã—512  purple shaft, gold band at the top, rounded gold cap at the bottom, soft highlight
#   Magic_Wand_Star.png     256Ã—256  golden five-point star (bevelled, shine, warm brown cartoon edge) â€“ the wand tip
# The star is a separate sprite so the tip can glow / pulse on its own; it sits on the top of the handle.
# usage: powershell -File draw_magic_wand.ps1 [-OutDir <folder>]   (default: Assets/_PotionPals/Art/UI/Booster)
param([string]$OutDir = "")
Add-Type -AssemblyName System.Drawing
if ($OutDir -eq "") { $OutDir = Join-Path $PSScriptRoot "..\..\Assets\_PotionPals\Art\UI\Booster" }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Force $OutDir | Out-Null }

function C([string]$hex, [int]$a = 255) { $c = [System.Drawing.ColorTranslator]::FromHtml($hex); return [System.Drawing.Color]::FromArgb($a, $c.R, $c.G, $c.B) }
function Pt([double]$x, [double]$y) { return New-Object System.Drawing.PointF ([single]$x), ([single]$y) }
function Rf([double]$x, [double]$y, [double]$w, [double]$h) { return New-Object System.Drawing.RectangleF ([single]$x), ([single]$y), ([single]$w), ([single]$h) }
function NewCanvas([int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent); return @($bmp, $g)
}
function Save($bmp, [string]$name) { $p = Join-Path $OutDir $name; $bmp.Save($p, [System.Drawing.Imaging.ImageFormat]::Png); Write-Output ("wrote " + $p) }
function RoundRect([double]$x, [double]$y, [double]$w, [double]$h, [double]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc((Rf $x $y $d $d), 180, 90); $p.AddArc((Rf ($x + $w - $d) $y $d $d), 270, 90)
    $p.AddArc((Rf ($x + $w - $d) ($y + $h - $d) $d $d), 0, 90); $p.AddArc((Rf $x ($y + $h - $d) $d $d), 90, 90)
    $p.CloseFigure(); return $p
}
function HGrad([System.Drawing.RectangleF]$r, [string]$a, [string]$b) {
    return New-Object System.Drawing.Drawing2D.LinearGradientBrush $r, (C $a), (C $b), ([System.Drawing.Drawing2D.LinearGradientMode]::Horizontal)
}
function VGrad([System.Drawing.RectangleF]$r, [string]$a, [string]$b) {
    return New-Object System.Drawing.Drawing2D.LinearGradientBrush $r, (C $a), (C $b), ([System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
}

# ------------------------------------------------------------------ handle (128 Ã— 512): top of the shaft at yâ‰ˆ36
$bmp, $g = NewCanvas 128 512
$edge = New-Object System.Drawing.Pen (C "#4A1A7A"), 7
$gold = New-Object System.Drawing.Pen (C "#9A5E1E"), 6
# purple shaft
$shaft = RoundRect 38 30 52 440 24
$g.FillPath((HGrad (Rf 38 30 52 440) "#D9A2FF" "#6E26B8"), $shaft)
$g.DrawPath($edge, $shaft)
# soft highlight down the left side
$hl = RoundRect 47 60 10 360 5
$g.FillPath((New-Object System.Drawing.SolidBrush (C "#FFFFFF" 110)), $hl)
# gold band just under the star
$band = RoundRect 32 30 64 46 14
$g.FillPath((VGrad (Rf 32 30 64 46) "#FFF0A0" "#E59A28"), $band); $g.DrawPath($gold, $band)
# gold rings along the shaft
foreach ($y in @(250, 268)) { $r = RoundRect 36 $y 56 12 6; $g.FillPath((VGrad (Rf 36 $y 56 12) "#FFE27A" "#D8901E"), $r); $g.DrawPath((New-Object System.Drawing.Pen (C "#9A5E1E"), 3), $r) }
# rounded gold cap at the bottom
$cap = RoundRect 30 420 68 72 30
$g.FillPath((VGrad (Rf 30 420 68 72) "#FFF0A0" "#D8861A"), $cap); $g.DrawPath($gold, $cap)
$g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#FFFFFF" 150)), (Rf 44 432 16 22))
Save $bmp "Magic_Wand_Handle.png"; $g.Dispose(); $bmp.Dispose()

# ------------------------------------------------------------------ star tip (256 Ã— 256)
function StarPath([double]$cx, [double]$cy, [double]$ro, [double]$ri, [double]$rot) {
    $pts = New-Object 'System.Collections.Generic.List[System.Drawing.PointF]'
    for ($i = 0; $i -lt 10; $i++) {
        $r = if ($i % 2 -eq 0) { $ro } else { $ri }
        $a = ($rot - 90 + $i * 36) * [Math]::PI / 180
        $pts.Add((Pt ($cx + [Math]::Cos($a) * $r) ($cy + [Math]::Sin($a) * $r)))
    }
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddPolygon($pts.ToArray()); return $p
}
$bmp, $g = NewCanvas 256 256
$star = StarPath 128 134 112 54 0
$pen = New-Object System.Drawing.Pen (C "#8E5414"), 14; $pen.LineJoin = 'Round'; $g.DrawPath($pen, $star)
$pg = New-Object System.Drawing.Drawing2D.PathGradientBrush $star
$pg.CenterPoint = Pt 118 110; $pg.CenterColor = C "#FFF6B0"; $pg.SurroundColors = @(C "#F2A126")
$g.FillPath($pg, $star)
# bevel: a lighter inner star + darker lower facets
$inner = StarPath 128 134 66 32 0
$ig = New-Object System.Drawing.Drawing2D.PathGradientBrush $inner
$ig.CenterPoint = Pt 122 118; $ig.CenterColor = C "#FFFBD8"; $ig.SurroundColors = @(C "#FFD45A" 200)
$g.FillPath($ig, $inner)
# shine
$g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#FFFFFF" 170)), (Rf 92 70 30 20))
$g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#FFFFFF" 120)), (Rf 128 64 12 9))
Save $bmp "Magic_Wand_Star.png"; $g.Dispose(); $bmp.Dispose()
