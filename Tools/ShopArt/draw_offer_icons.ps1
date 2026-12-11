# Magic Shop offer icons (Remove Ads, Restore Purchases) in the style of the booster icons: a gold ring around a glossy
# purple disc, with a cream glyph outlined in deep purple. 256×256 RGBA PNGs, antialiased GDI+ drawing.
# usage: powershell -File draw_offer_icons.ps1 [-OutDir <folder>]   (default: Assets/_PotionPals/Art/UI/Shop)
param([string]$OutDir = "")
Add-Type -AssemblyName System.Drawing
if ($OutDir -eq "") { $OutDir = Join-Path $PSScriptRoot "..\..\Assets\_PotionPals\Art\UI\Shop" }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)

function C([string]$hex, [int]$a = 255) { $c = [System.Drawing.ColorTranslator]::FromHtml($hex); return [System.Drawing.Color]::FromArgb($a, $c.R, $c.G, $c.B) }
function Pt([double]$x, [double]$y) { return New-Object System.Drawing.PointF ([single]$x), ([single]$y) }
function Rf([double]$x, [double]$y, [double]$w, [double]$h) { return New-Object System.Drawing.RectangleF ([single]$x), ([single]$y), ([single]$w), ([single]$h) }
function Circle([double]$cx, [double]$cy, [double]$r) { return Rf ($cx - $r) ($cy - $r) (2 * $r) (2 * $r) }
function RoundRect([double]$x, [double]$y, [double]$w, [double]$h, [double]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc((Rf $x $y $d $d), 180, 90); $p.AddArc((Rf ($x + $w - $d) $y $d $d), 270, 90)
    $p.AddArc((Rf ($x + $w - $d) ($y + $h - $d) $d $d), 0, 90); $p.AddArc((Rf $x ($y + $h - $d) $d $d), 90, 90)
    $p.CloseFigure(); return $p
}
function VGrad([System.Drawing.RectangleF]$r, $top, $bottom) { return New-Object System.Drawing.Drawing2D.LinearGradientBrush $r, $top, $bottom, 90 }

function New-Canvas {
    $bmp = New-Object System.Drawing.Bitmap 256, 256, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    $g.TextRenderingHint = 'AntiAliasGridFit'; $g.Clear([System.Drawing.Color]::Transparent)
    return @($bmp, $g)
}

# gold ring + glossy purple disc (booster icon frame)
function Draw-Badge($g) {
    $cx = 128; $cy = 128
    $g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#000000" 60)), (Circle $cx ($cy + 5) 122))          # soft drop shadow
    $g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#7A3A0E")), (Circle $cx $cy 122))                    # dark rim
    $g.FillEllipse((VGrad (Circle $cx $cy 118) (C "#FFE58A") (C "#E2801A")), (Circle $cx $cy 118))                # gold ring
    $g.FillEllipse((VGrad (Circle $cx $cy 104) (C "#C8701A") (C "#FFD45E")), (Circle $cx $cy 104))                # inner bevel (reversed)
    $disc = Circle $cx $cy 98
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath; $path.AddEllipse($disc)
    $pg = New-Object System.Drawing.Drawing2D.PathGradientBrush $path
    $pg.CenterPoint = Pt $cx ($cy - 22); $pg.CenterColor = C "#B65BE3"; $pg.SurroundColors = @(C "#4E1585")
    $g.FillPath($pg, $path)                                                                                      # purple disc
    $g.DrawEllipse((New-Object System.Drawing.Pen (C "#3A0F66" 160), 3), $disc)
    $gloss = Rf ($cx - 70) ($cy - 92) 140 70
    $g.FillEllipse((VGrad $gloss (C "#FFFFFF" 70) (C "#FFFFFF" 0)), $gloss)                                       # top gloss
}

function Save($bmp, [string]$name) {
    $path = Join-Path $OutDir $name
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-Output ("wrote " + $path)
}

$Outline = C "#3A1460"; $CreamTop = C "#FFF8E6"; $CreamBot = C "#F3D49A"

# ------------------------------------------------------------------ Remove Ads: a cream TV with "AD", under a red no-sign
$bmp, $g = New-Canvas
Draw-Badge $g
$round = [System.Drawing.Drawing2D.LineCap]::Round
$stand = New-Object System.Drawing.Drawing2D.GraphicsPath
$stand.AddPolygon(@((Pt 114 156), (Pt 142 156), (Pt 150 176), (Pt 106 176)))
$g.FillPath((New-Object System.Drawing.SolidBrush $Outline), $stand)
$g.FillPath((New-Object System.Drawing.SolidBrush (C "#E8B868")), (RoundRect 92 170 72 14 7))
$g.DrawPath((New-Object System.Drawing.Pen $Outline, 5), (RoundRect 92 170 72 14 7))
$tv = RoundRect 62 76 132 88 18
$g.FillPath((VGrad (Rf 62 76 132 88) $CreamTop $CreamBot), $tv)
$g.DrawPath((New-Object System.Drawing.Pen $Outline, 7), $tv)
$screen = RoundRect 75 88 106 64 10
$g.FillPath((VGrad (Rf 75 88 106 64) (C "#7B3DB8") (C "#4A1C80")), $screen)
$font = New-Object System.Drawing.Font "Arial Black", 40, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
$fmt = New-Object System.Drawing.StringFormat; $fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
$g.DrawString("AD", $font, (New-Object System.Drawing.SolidBrush (C "#FFE58A")), (Rf 75 91 106 64), $fmt)
# no-sign badge in the lower-right corner: outlined white disc, red ring + slash (the "AD" stays readable)
$bx = 170; $by = 160; $br = 30
$g.FillEllipse((New-Object System.Drawing.SolidBrush $Outline), (Circle $bx $by ($br + 6)))
$g.FillEllipse((New-Object System.Drawing.SolidBrush (C "#FFFFFF")), (Circle $bx $by $br))
$red = New-Object System.Drawing.Pen (C "#EF3F58"), 9; $red.StartCap = $round; $red.EndCap = $round
$g.DrawEllipse($red, (Circle $bx $by ($br - 6)))
$d = ($br - 6) * 0.7071
$g.DrawLine($red, (Pt ($bx - $d) ($by - $d)), (Pt ($bx + $d) ($by + $d)))
Save $bmp "Icon_RemoveAds.png"; $g.Dispose(); $bmp.Dispose()

# ------------------------------------------------------------------ Restore Purchases: two cream arrows circling a sparkle
$bmp, $g = New-Canvas
Draw-Badge $g
function Draw-Arrow($g, [double]$start, [double]$sweep, [double]$r, $pen) {
    $g.DrawArc($pen, (Circle 128 128 $r), [single]$start, [single]$sweep)
}
function Arrow-Head([double]$deg, [double]$r, [double]$grow) {
    $a = $deg * [math]::PI / 180; $px = 128 + $r * [math]::Cos($a); $py = 128 + $r * [math]::Sin($a)
    $tx = -[math]::Sin($a); $ty = [math]::Cos($a); $nx = [math]::Cos($a); $ny = [math]::Sin($a)   # clockwise tangent, radial
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddPolygon(@((Pt ($px + $tx * (30 + $grow)) ($py + $ty * (30 + $grow))),
                    (Pt ($px + $nx * (24 + $grow) - $tx * (4 + $grow)) ($py + $ny * (24 + $grow) - $ty * (4 + $grow))),
                    (Pt ($px - $nx * (24 + $grow) - $tx * (4 + $grow)) ($py - $ny * (24 + $grow) - $ty * (4 + $grow)))))
    return $p
}
$r = 58
$outlinePen = New-Object System.Drawing.Pen $Outline, 32; $outlinePen.StartCap = $round; $outlinePen.EndCap = 'Flat'
$creamPen = New-Object System.Drawing.Pen ((VGrad (Circle 128 128 ($r + 16)) $CreamTop $CreamBot)), 20; $creamPen.StartCap = $round; $creamPen.EndCap = 'Flat'
foreach ($start in 200, 20) {
    Draw-Arrow $g $start 118 $r $outlinePen
    $g.FillPath((New-Object System.Drawing.SolidBrush $Outline), (Arrow-Head ($start + 118) $r 6))
}
foreach ($start in 200, 20) {
    Draw-Arrow $g $start 118 $r $creamPen
    $g.FillPath((VGrad (Circle 128 128 ($r + 30)) $CreamTop $CreamBot), (Arrow-Head ($start + 118) $r 0))
}
# central sparkle (4-point gold star)
$star = New-Object System.Drawing.Drawing2D.GraphicsPath
$pts = @(); for ($i = 0; $i -lt 8; $i++) { $ang = ($i * 45 - 90) * [math]::PI / 180; $rr = if ($i % 2 -eq 0) { 30 } else { 9 }; $pts += Pt (128 + $rr * [math]::Cos($ang)) (128 + $rr * [math]::Sin($ang)) }
$star.AddPolygon($pts)
$g.DrawPath((New-Object System.Drawing.Pen $Outline, 6), $star)
$g.FillPath((VGrad (Rf 98 98 60 60) (C "#FFF3B0") (C "#FFB52E")), $star)
foreach ($s in @(@(176, 86, 7), @(84, 176, 6))) {
    $sp = New-Object System.Drawing.Drawing2D.GraphicsPath; $q = @()
    for ($i = 0; $i -lt 8; $i++) { $ang = ($i * 45 - 90) * [math]::PI / 180; $rr = if ($i % 2 -eq 0) { $s[2] * 2 } else { $s[2] * 0.6 }; $q += Pt ($s[0] + $rr * [math]::Cos($ang)) ($s[1] + $rr * [math]::Sin($ang)) }
    $sp.AddPolygon($q); $g.FillPath((New-Object System.Drawing.SolidBrush (C "#FFF6D0")), $sp)
}
Save $bmp "Icon_Restore.png"; $g.Dispose(); $bmp.Dispose()
