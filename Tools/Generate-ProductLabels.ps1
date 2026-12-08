<#
.SYNOPSIS
  Draws the product label textures (PNG) for KurdiMart's fictional local brands.

.DESCRIPTION
  Called by the Unity builder (KurdiMart > Build Phase 1 Content) when label PNGs are missing,
  or by hand to redraw them. Uses GDI+ (Windows), which shapes Kurdish Sorani and Arabic
  correctly with IBM Plex Sans Arabic. All brands and artwork are original; no real logos.

  The spec file is a JSON array; each entry:
    Out, Layout (wrap | carton | bag), Width, Height, Split (0..1, carton only),
    Brand, NameCkb, NameAr, NameEn, Weight, Color, Accent, Style (solid | light),
    Motif, MotifColor, Seed

  Layouts:
    wrap   = [front][front]  (cylinder labels: bottles, cans, jars)
    carton = [front][side]   (front/back faces use the left part, side faces the right part)
    bag    = [front][back]   (pillow bags)

.EXAMPLE
  .\Tools\Generate-ProductLabels.ps1 -Spec Temp\km_labels.json -FontRegular Assets\_Game\UI\Fonts\IBMPlexSansArabic-Regular.ttf -FontBold Assets\_Game\UI\Fonts\IBMPlexSansArabic-Bold.ttf
#>
param(
    [Parameter(Mandatory = $true)] [string]$Spec,
    [Parameter(Mandatory = $true)] [string]$FontRegular,
    [Parameter(Mandatory = $true)] [string]$FontBold
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$script:Fonts = New-Object System.Drawing.Text.PrivateFontCollection
$script:Fonts.AddFontFile((Resolve-Path $FontRegular).Path)
$script:Fonts.AddFontFile((Resolve-Path $FontBold).Path)
$script:Regular = $script:Fonts.Families | Where-Object { $_.IsStyleAvailable([System.Drawing.FontStyle]::Regular) } | Select-Object -First 1
$script:Bold = $script:Fonts.Families | Where-Object { $_.IsStyleAvailable([System.Drawing.FontStyle]::Bold) } | Select-Object -First 1
if ($null -eq $script:Regular) { $script:Regular = $script:Fonts.Families[0] }
if ($null -eq $script:Bold) { $script:Bold = $script:Regular }

$script:Format = New-Object System.Drawing.StringFormat
$script:Format.Alignment = [System.Drawing.StringAlignment]::Center
$script:Format.LineAlignment = [System.Drawing.StringAlignment]::Center
$script:Format.FormatFlags = [System.Drawing.StringFormatFlags]::NoWrap
$script:Format.Trimming = [System.Drawing.StringTrimming]::None

# ---------- colors ----------

function New-Color([string]$Hex, [int]$Alpha = 255) {
    $c = [System.Drawing.ColorTranslator]::FromHtml($Hex)
    [System.Drawing.Color]::FromArgb($Alpha, $c.R, $c.G, $c.B)
}

# Factor < 1 darkens, > 1 mixes toward white (2 = white).
function Get-Shade([System.Drawing.Color]$Color, [double]$Factor, [int]$Alpha = -1) {
    if ($Alpha -lt 0) { $Alpha = $Color.A }
    if ($Factor -le 1) {
        $r = $Color.R * $Factor; $g = $Color.G * $Factor; $b = $Color.B * $Factor
    } else {
        $t = [Math]::Min(1.0, $Factor - 1)
        $r = $Color.R + (255 - $Color.R) * $t; $g = $Color.G + (255 - $Color.G) * $t; $b = $Color.B + (255 - $Color.B) * $t
    }
    [System.Drawing.Color]::FromArgb($Alpha, [int]$r, [int]$g, [int]$b)
}

function Get-Brush([System.Drawing.Color]$Color) { New-Object System.Drawing.SolidBrush($Color) }

function Get-IsDark([System.Drawing.Color]$Color) { (0.299 * $Color.R + 0.587 * $Color.G + 0.114 * $Color.B) -lt 150 }

# ---------- drawing helpers (everything cast to single so GDI+ picks the float overloads) ----------

function New-RoundRect([double]$X, [double]$Y, [double]$W, [double]$H, [double]$R) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [single]([Math]::Max(1, [Math]::Min($R * 2, [Math]::Min($W, $H))))
    $path.AddArc([single]$X, [single]$Y, $d, $d, [single]180, [single]90)
    $path.AddArc([single]($X + $W - $d), [single]$Y, $d, $d, [single]270, [single]90)
    $path.AddArc([single]($X + $W - $d), [single]($Y + $H - $d), $d, $d, [single]0, [single]90)
    $path.AddArc([single]$X, [single]($Y + $H - $d), $d, $d, [single]90, [single]90)
    $path.CloseFigure()
    $path
}

function Fill-RoundRect($G, [System.Drawing.Color]$Color, [double]$X, [double]$Y, [double]$W, [double]$H, [double]$R) {
    $path = New-RoundRect $X $Y $W $H $R
    $brush = Get-Brush $Color
    $G.FillPath($brush, $path)
    $brush.Dispose(); $path.Dispose()
}

function Fill-Ellipse($G, [System.Drawing.Color]$Color, [double]$X, [double]$Y, [double]$W, [double]$H) {
    $brush = Get-Brush $Color
    $G.FillEllipse($brush, [single]$X, [single]$Y, [single]$W, [single]$H)
    $brush.Dispose()
}

function Fill-Rect($G, [System.Drawing.Color]$Color, [double]$X, [double]$Y, [double]$W, [double]$H) {
    $brush = Get-Brush $Color
    $G.FillRectangle($brush, [single]$X, [single]$Y, [single]$W, [single]$H)
    $brush.Dispose()
}

function Fill-Polygon($G, [System.Drawing.Color]$Color, [double[]]$Coords) {
    $points = New-Object 'System.Drawing.PointF[]' ($Coords.Length / 2)
    for ($i = 0; $i -lt $points.Length; $i++) {
        $points[$i] = New-Object System.Drawing.PointF([single]$Coords[2 * $i], [single]$Coords[2 * $i + 1])
    }
    $brush = Get-Brush $Color
    $G.FillPolygon($brush, $points)
    $brush.Dispose()
}

function Draw-Line($G, [System.Drawing.Color]$Color, [double]$Width, [double]$X1, [double]$Y1, [double]$X2, [double]$Y2) {
    $pen = New-Object System.Drawing.Pen($Color, [single]$Width)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $G.DrawLine($pen, [single]$X1, [single]$Y1, [single]$X2, [single]$Y2)
    $pen.Dispose()
}

function Fill-Gradient($G, [System.Drawing.Color]$Top, [System.Drawing.Color]$Bottom, [double]$X, [double]$Y, [double]$W, [double]$H) {
    $rect = New-Object System.Drawing.RectangleF([single]$X, [single]($Y - 1), [single]$W, [single]($H + 2))
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $Top, $Bottom, [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $G.FillRectangle($brush, [single]$X, [single]$Y, [single]$W, [single]$H)
    $brush.Dispose()
}

# Largest font (up to Start px) that fits the text on one line in MaxW x MaxH.
function Get-FittedFont($G, [string]$Text, [bool]$IsBold, [double]$MaxW, [double]$MaxH, [double]$Start) {
    $family = $script:Regular
    $style = [System.Drawing.FontStyle]::Regular
    if ($IsBold) { $family = $script:Bold; $style = [System.Drawing.FontStyle]::Bold }
    $size = [Math]::Max(6, $Start)
    while ($true) {
        $font = New-Object System.Drawing.Font($family, [single]$size, $style, [System.Drawing.GraphicsUnit]::Pixel)
        $m = $G.MeasureString($Text, $font, (New-Object System.Drawing.SizeF([single]10000, [single]10000)), $script:Format)
        if (($m.Width -le $MaxW -and $m.Height -le $MaxH) -or $size -le 6) { return $font }
        $font.Dispose()
        $size = $size * 0.92
    }
}

function Draw-Text($G, [string]$Text, [bool]$IsBold, [System.Drawing.Color]$Color, [double]$X, [double]$Y, [double]$W, [double]$H,
                   [double]$Start = 0, [bool]$Shadow = $false) {
    if ([string]::IsNullOrWhiteSpace($Text)) { return }
    if ($Start -le 0) { $Start = $H * 0.95 }
    $font = Get-FittedFont $G $Text $IsBold ($W * 0.94) ($H * 1.15) $Start
    if ($Shadow) {
        $sb = Get-Brush ([System.Drawing.Color]::FromArgb(90, 0, 0, 0))
        $off = [Math]::Max(1.5, $font.Size * 0.045)
        $G.DrawString($Text, $font, $sb, (New-Object System.Drawing.RectangleF([single]($X + $off), [single]($Y + $off), [single]$W, [single]$H)), $script:Format)
        $sb.Dispose()
    }
    $brush = Get-Brush $Color
    $G.DrawString($Text, $font, $brush, (New-Object System.Drawing.RectangleF([single]$X, [single]$Y, [single]$W, [single]$H)), $script:Format)
    $brush.Dispose(); $font.Dispose()
}

# ---------- motifs (drawn behind the text in the given box) ----------

function Draw-Motif($G, [string]$Motif, [System.Drawing.Color]$Base, [System.Drawing.Color]$MotifColor, [System.Random]$Rng,
                    [double]$X, [double]$Y, [double]$W, [double]$H) {
    $state = $G.Save()
    $G.SetClip((New-Object System.Drawing.RectangleF([single]$X, [single]$Y, [single]$W, [single]$H)))
    switch ($Motif) {
        'mountains' {
            Fill-Ellipse $G (New-Color '#FFE8A3' 200) ($X + $W * 0.62) ($Y + $H * 0.08) ($W * 0.22) ($W * 0.22)
            Fill-Polygon $G (Get-Shade $Base 1.35 160) @($X, ($Y + $H), ($X + $W * 0.28), ($Y + $H * 0.35), ($X + $W * 0.5), ($Y + $H * 0.7),
                ($X + $W * 0.72), ($Y + $H * 0.25), ($X + $W), ($Y + $H * 0.65), ($X + $W), ($Y + $H))
            Fill-Polygon $G (New-Color '#FFFFFF' 230) @(($X + $W * 0.72), ($Y + $H * 0.25), ($X + $W * 0.64), ($Y + $H * 0.4), ($X + $W * 0.7), ($Y + $H * 0.37),
                ($X + $W * 0.74), ($Y + $H * 0.42), ($X + $W * 0.8), ($Y + $H * 0.36))
            Fill-Polygon $G (Get-Shade $Base 0.65 220) @($X, ($Y + $H), ($X + $W * 0.18), ($Y + $H * 0.6), ($X + $W * 0.4), ($Y + $H * 0.85),
                ($X + $W * 0.6), ($Y + $H * 0.55), ($X + $W * 0.85), ($Y + $H * 0.9), ($X + $W), ($Y + $H * 0.8), ($X + $W), ($Y + $H))
        }
        'sun' {
            $cx = $X + $W * 0.5; $cy = $Y + $H * 0.62; $r = [Math]::Min($W, $H) * 0.3
            for ($i = 0; $i -lt 16; $i++) {
                $a = $i * [Math]::PI / 8
                Draw-Line $G (Get-Shade $MotifColor 1.0 150) ($r * 0.18) ($cx + [Math]::Cos($a) * $r * 1.2) ($cy + [Math]::Sin($a) * $r * 1.2) ($cx + [Math]::Cos($a) * $r * 1.9) ($cy + [Math]::Sin($a) * $r * 1.9)
            }
            Fill-Ellipse $G (Get-Shade $MotifColor 1.0 210) ($cx - $r) ($cy - $r) ($r * 2) ($r * 2)
            Fill-Ellipse $G (Get-Shade $MotifColor 0.55 200) ($cx - $r * 0.45) ($cy - $r * 0.45) ($r * 0.9) ($r * 0.9)
        }
        'leaf' {
            for ($i = 0; $i -lt 5; $i++) {
                $state2 = $G.Save()
                $G.TranslateTransform([single]($X + $W * (0.15 + 0.17 * $i)), [single]($Y + $H * (0.55 + 0.2 * (($i % 2) - 0.5))))
                $G.RotateTransform([single](-40 + 20 * $i))
                $lw = $W * 0.22; $lh = $H * 0.55
                Fill-Ellipse $G (Get-Shade $MotifColor (0.8 + 0.1 * ($i % 3)) 215) (-$lw / 2) (-$lh / 2) $lw $lh
                Draw-Line $G (Get-Shade $MotifColor 1.4 200) ($lw * 0.06) 0 (-$lh * 0.45) 0 ($lh * 0.45)
                $G.Restore($state2)
            }
        }
        'wheat' {
            for ($s = 0; $s -lt 3; $s++) {
                $sx = $X + $W * (0.3 + 0.2 * $s); $top = $Y + $H * (0.08 + 0.06 * ($s % 2)); $bottom = $Y + $H
                Draw-Line $G (Get-Shade $MotifColor 0.8 220) ($W * 0.012) $sx $top $sx $bottom
                for ($k = 0; $k -lt 6; $k++) {
                    $gy = $top + $k * $H * 0.075; $gw = $W * 0.05; $gh = $H * 0.11
                    Fill-Ellipse $G (Get-Shade $MotifColor 1.0 235) ($sx - $gw * 1.05) $gy $gw $gh
                    Fill-Ellipse $G (Get-Shade $MotifColor 0.9 235) ($sx + $gw * 0.05) ($gy + $gh * 0.25) $gw $gh
                }
            }
        }
        'grains' {
            Fill-RoundRect $G (Get-Shade $Base 0.55 150) ($X + $W * 0.12) ($Y + $H * 0.12) ($W * 0.76) ($H * 0.8) ($H * 0.2)
            for ($i = 0; $i -lt 140; $i++) {
                $gx = $X + $W * (0.14 + 0.7 * $Rng.NextDouble()); $gy = $Y + $H * (0.14 + 0.74 * $Rng.NextDouble())
                $gs = $W * (0.03 + 0.015 * $Rng.NextDouble())
                Fill-Ellipse $G (Get-Shade $MotifColor (0.85 + 0.3 * $Rng.NextDouble()) 240) $gx $gy ($gs * 1.6) $gs
            }
        }
        'drops' {
            for ($i = 0; $i -lt 3; $i++) {
                $dx = $X + $W * (0.25 + 0.25 * $i); $dy = $Y + $H * (0.35 + 0.15 * ($i % 2)); $r = $W * (0.09 - 0.015 * ($i % 2))
                Fill-Polygon $G (Get-Shade $MotifColor 1.0 190) @(($dx), ($dy - $r * 2.2), ($dx - $r * 0.95), ($dy), ($dx + $r * 0.95), ($dy))
                Fill-Ellipse $G (Get-Shade $MotifColor 1.0 190) ($dx - $r) ($dy - $r) ($r * 2) ($r * 2)
                Fill-Ellipse $G (New-Color '#FFFFFF' 170) ($dx - $r * 0.5) ($dy - $r * 0.6) ($r * 0.45) ($r * 0.6)
            }
        }
        'waves' {
            for ($i = 0; $i -lt 4; $i++) {
                $pen = New-Object System.Drawing.Pen((Get-Shade $MotifColor (0.9 + 0.15 * $i) 170), [single]($H * 0.09))
                $wy = $Y + $H * (0.25 + 0.2 * $i)
                $G.DrawBezier($pen, [single]$X, [single]$wy, [single]($X + $W * 0.33), [single]($wy - $H * 0.22),
                    [single]($X + $W * 0.66), [single]($wy + $H * 0.22), [single]($X + $W), [single]$wy)
                $pen.Dispose()
            }
        }
        'flower' {
            $cx = $X + $W * 0.5; $cy = $Y + $H * 0.55; $r = [Math]::Min($W, $H) * 0.2
            for ($i = 0; $i -lt 8; $i++) {
                $a = $i * [Math]::PI / 4
                Fill-Ellipse $G (Get-Shade $MotifColor 1.0 210) ($cx + [Math]::Cos($a) * $r * 1.1 - $r * 0.7) ($cy + [Math]::Sin($a) * $r * 1.1 - $r * 0.7) ($r * 1.4) ($r * 1.4)
            }
            Fill-Ellipse $G (New-Color '#8B5A00' 230) ($cx - $r * 0.7) ($cy - $r * 0.7) ($r * 1.4) ($r * 1.4)
        }
        'fruit' {
            for ($i = 0; $i -lt 3; $i++) {
                $r = [Math]::Min($W, $H) * (0.26 - 0.04 * $i)
                $fx = $X + $W * (0.3 + 0.25 * $i); $fy = $Y + $H * (0.62 - 0.1 * ($i % 2))
                Fill-Ellipse $G (Get-Shade $MotifColor 0.85 240) ($fx - $r) ($fy - $r) ($r * 2) ($r * 2)
                Fill-Ellipse $G (Get-Shade $MotifColor 1.1 240) ($fx - $r * 0.85) ($fy - $r * 0.9) ($r * 1.6) ($r * 1.6)
                Fill-Ellipse $G (New-Color '#FFFFFF' 120) ($fx - $r * 0.55) ($fy - $r * 0.6) ($r * 0.45) ($r * 0.35)
                Fill-Polygon $G (New-Color '#2F9E44' 240) @(($fx), ($fy - $r * 1.15), ($fx - $r * 0.4), ($fy - $r * 0.8), ($fx + $r * 0.05), ($fy - $r * 0.9), ($fx + $r * 0.45), ($fy - $r * 0.75))
            }
        }
        'ovals' {
            for ($i = 0; $i -lt 6; $i++) {
                $ow = $W * 0.24; $oh = $H * 0.2
                $ox = $X + $W * (0.08 + 0.29 * ($i % 3)) + [int]($i -ge 3) * $W * 0.12; $oy = $Y + $H * (0.35 + 0.28 * [Math]::Floor($i / 3))
                Fill-Ellipse $G (Get-Shade $MotifColor 0.75 235) $ox $oy $ow $oh
                Fill-Ellipse $G (Get-Shade $MotifColor 1.0 235) ($ox + $ow * 0.08) ($oy + $oh * 0.08) ($ow * 0.84) ($oh * 0.7)
                Fill-Ellipse $G (New-Color '#FFFFFF' 90) ($ox + $ow * 0.25) ($oy + $oh * 0.18) ($ow * 0.3) ($oh * 0.2)
            }
        }
        'bubbles' {
            for ($i = 0; $i -lt 18; $i++) {
                $r = $W * (0.03 + 0.07 * $Rng.NextDouble())
                $bx = $X + $W * $Rng.NextDouble(); $by = $Y + $H * (0.2 + 0.8 * $Rng.NextDouble())
                $pen = New-Object System.Drawing.Pen((New-Color '#FFFFFF' 190), [single]([Math]::Max(1.5, $r * 0.15)))
                $G.DrawEllipse($pen, [single]($bx - $r), [single]($by - $r), [single]($r * 2), [single]($r * 2))
                $pen.Dispose()
                Fill-Ellipse $G (New-Color '#FFFFFF' 70) ($bx - $r * 0.5) ($by - $r * 0.6) ($r * 0.5) ($r * 0.4)
            }
        }
        'cubes' {
            for ($i = 0; $i -lt 7; $i++) {
                $s = $W * 0.15
                $cx = $X + $W * (0.1 + 0.13 * $i); $cy = $Y + $H * (0.55 + 0.12 * (($i % 3) - 1))
                Fill-Polygon $G (New-Color '#FFFFFF' 245) @($cx, $cy, ($cx + $s * 0.5), ($cy - $s * 0.3), ($cx + $s * 1.5), ($cy - $s * 0.3), ($cx + $s), $cy)
                Fill-Rect $G (New-Color '#EEF2F6' 245) $cx $cy $s $s
                Fill-Polygon $G (New-Color '#D0D7DE' 245) @(($cx + $s), $cy, ($cx + $s * 1.5), ($cy - $s * 0.3), ($cx + $s * 1.5), ($cy + $s * 0.7), ($cx + $s), ($cy + $s))
            }
        }
        'seeds' {
            for ($i = 0; $i -lt 26; $i++) {
                $state2 = $G.Save()
                $G.TranslateTransform([single]($X + $W * $Rng.NextDouble()), [single]($Y + $H * (0.25 + 0.75 * $Rng.NextDouble())))
                $G.RotateTransform([single](360 * $Rng.NextDouble()))
                $sw = $W * 0.06; $sh = $W * 0.12
                Fill-Ellipse $G (New-Color '#2B2B2B' 240) (-$sw / 2) (-$sh / 2) $sw $sh
                Draw-Line $G (New-Color '#E9ECEF' 220) ($sw * 0.12) (-$sw * 0.2) (-$sh * 0.35) (-$sw * 0.2) ($sh * 0.35)
                Draw-Line $G (New-Color '#E9ECEF' 220) ($sw * 0.12) ($sw * 0.2) (-$sh * 0.35) ($sw * 0.2) ($sh * 0.35)
                $G.Restore($state2)
            }
        }
        'clouds' {
            for ($i = 0; $i -lt 5; $i++) {
                $r = $W * (0.12 + 0.05 * ($i % 2))
                Fill-Ellipse $G (New-Color '#FFFFFF' 200) ($X + $W * (0.05 + 0.2 * $i) - $r * 0.2) ($Y + $H * (0.55 + 0.08 * ($i % 2))) ($r * 2) ($r * 1.4)
            }
        }
        'phone' {
            $ph = $H * 0.92; $pw = [Math]::Min($W * 0.42, $ph * 0.5)
            $px = $X + ($W - $pw) / 2; $py = $Y + $H * 0.06
            Fill-RoundRect $G (New-Color '#0B0C0E' 250) $px $py $pw $ph ($pw * 0.16)
            $sx = $px + $pw * 0.06; $sy = $py + $pw * 0.06; $sw = $pw * 0.88; $sh = $ph - $pw * 0.12
            Fill-Gradient $G (Get-Shade $MotifColor 1.0 255) (Get-Shade $MotifColor 0.45 255) $sx $sy $sw $sh
            Fill-Ellipse $G (New-Color '#FFFFFF' 70) ($sx + $sw * 0.1) ($sy + $sh * 0.3) ($sw * 0.8) ($sw * 0.8)
            Fill-Ellipse $G (New-Color '#0B0C0E' 255) ($px + $pw * 0.46) ($py + $pw * 0.1) ($pw * 0.08) ($pw * 0.08)
        }
        'chip' {
            $s = [Math]::Min($W, $H) * 0.62
            $cx = $X + ($W - $s) / 2; $cy = $Y + ($H - $s) / 2
            for ($i = 0; $i -lt 6; $i++) {
                $t = $cx + $s * (0.12 + $i * 0.152)
                Draw-Line $G (New-Color '#D4AF37' 230) ($s * 0.04) $t ($cy - $s * 0.12) $t ($cy + $s * 1.12)
                $t2 = $cy + $s * (0.12 + $i * 0.152)
                Draw-Line $G (New-Color '#D4AF37' 230) ($s * 0.04) ($cx - $s * 0.12) $t2 ($cx + $s * 1.12) $t2
            }
            Fill-RoundRect $G (New-Color '#1B1E24' 255) $cx $cy $s $s ($s * 0.08)
            Fill-RoundRect $G (Get-Shade $MotifColor 1.0 255) ($cx + $s * 0.22) ($cy + $s * 0.22) ($s * 0.56) ($s * 0.56) ($s * 0.05)
            Fill-RoundRect $G (New-Color '#FFFFFF' 60) ($cx + $s * 0.3) ($cy + $s * 0.3) ($s * 0.4) ($s * 0.12) ($s * 0.04)
        }
        'circuit' {
            $pen = New-Object System.Drawing.Pen((Get-Shade $MotifColor 1.0 200), [single]([Math]::Max(1.5, $W * 0.012)))
            for ($i = 0; $i -lt 14; $i++) {
                $ax = $X + $W * $Rng.NextDouble(); $ay = $Y + $H * $Rng.NextDouble()
                $bx = $ax + $W * (0.1 + 0.25 * $Rng.NextDouble()) * (1 - 2 * ($i % 2)); $by = $ay
                $cyy = $by + $H * (0.1 + 0.3 * $Rng.NextDouble())
                $G.DrawLine($pen, [single]$ax, [single]$ay, [single]$bx, [single]$by)
                $G.DrawLine($pen, [single]$bx, [single]$by, [single]($bx + $W * 0.05), [single]$cyy)
                $d = $W * 0.035
                Fill-Ellipse $G (Get-Shade $MotifColor 1.0 230) ($ax - $d / 2) ($ay - $d / 2) $d $d
                Fill-Ellipse $G (Get-Shade $MotifColor 1.0 230) ($bx + $W * 0.05 - $d / 2) ($cyy - $d / 2) $d $d
            }
            $pen.Dispose()
        }
        'gamepad' {
            $gw = $W * 0.7; $gh = $gw * 0.45
            $gx = $X + ($W - $gw) / 2; $gy = $Y + ($H - $gh) / 2
            $body = New-Color '#0B0C0E' 245
            Fill-Ellipse $G $body $gx ($gy + $gh * 0.1) ($gw * 0.42) ($gh * 1.05)
            Fill-Ellipse $G $body ($gx + $gw * 0.58) ($gy + $gh * 0.1) ($gw * 0.42) ($gh * 1.05)
            Fill-RoundRect $G $body ($gx + $gw * 0.15) $gy ($gw * 0.7) ($gh * 0.75) ($gh * 0.3)
            $btn = Get-Shade $MotifColor 1.0 255
            Fill-Rect $G $btn ($gx + $gw * 0.17) ($gy + $gh * 0.32) ($gw * 0.14) ($gh * 0.1)
            Fill-Rect $G $btn ($gx + $gw * 0.19) ($gy + $gh * 0.22) ($gw * 0.1) ($gh * 0.3)
            foreach ($o in @(@(0.74, 0.18), @(0.8, 0.33), @(0.68, 0.33), @(0.74, 0.48))) {
                Fill-Ellipse $G $btn ($gx + $gw * $o[0]) ($gy + $gh * $o[1]) ($gw * 0.06) ($gw * 0.06)
            }
        }
        'headphones' {
            $cx = $X + $W / 2; $r = [Math]::Min($W, $H) * 0.36; $cy = $Y + $H * 0.55
            $pen = New-Object System.Drawing.Pen((New-Color '#0B0C0E' 245), [single]($r * 0.16))
            $G.DrawArc($pen, [single]($cx - $r), [single]($cy - $r), [single]($r * 2), [single]($r * 2), [single]180, [single]180)
            $pen.Dispose()
            Fill-RoundRect $G (New-Color '#0B0C0E' 250) ($cx - $r * 1.12) ($cy - $r * 0.1) ($r * 0.48) ($r * 0.8) ($r * 0.18)
            Fill-RoundRect $G (New-Color '#0B0C0E' 250) ($cx + $r * 0.64) ($cy - $r * 0.1) ($r * 0.48) ($r * 0.8) ($r * 0.18)
            Fill-Ellipse $G (Get-Shade $MotifColor 1.0 255) ($cx - $r * 1.0) ($cy + $r * 0.08) ($r * 0.24) ($r * 0.4)
            Fill-Ellipse $G (Get-Shade $MotifColor 1.0 255) ($cx + $r * 0.76) ($cy + $r * 0.08) ($r * 0.24) ($r * 0.4)
        }
        'bolt' {
            $bx = $X + $W * 0.5; $by = $Y + $H * 0.05; $s = [Math]::Min($W, $H) * 0.9
            Fill-Polygon $G (Get-Shade $MotifColor 1.0 235) @(($bx + $s * 0.12), $by, ($bx - $s * 0.22), ($by + $s * 0.55), ($bx - $s * 0.02), ($by + $s * 0.55),
                ($bx - $s * 0.14), ($by + $s * 0.98), ($bx + $s * 0.24), ($by + $s * 0.38), ($bx + $s * 0.04), ($by + $s * 0.38))
        }
        'stars' {
            for ($i = 0; $i -lt 22; $i++) {
                $sx = $X + $W * $Rng.NextDouble(); $sy = $Y + $H * $Rng.NextDouble(); $r = $W * (0.01 + 0.035 * $Rng.NextDouble())
                $coords = @()
                for ($k = 0; $k -lt 10; $k++) {
                    $a = -[Math]::PI / 2 + $k * [Math]::PI / 5
                    $rr = $r; if ($k % 2 -eq 1) { $rr = $r * 0.42 }
                    $coords += ($sx + [Math]::Cos($a) * $rr); $coords += ($sy + [Math]::Sin($a) * $rr)
                }
                Fill-Polygon $G (Get-Shade $MotifColor 1.0 (150 + $Rng.Next(0, 100))) $coords
            }
        }
        default { }
    }
    $G.Restore($state)
}

# ---------- panels ----------

function Draw-Front($G, $L, [System.Random]$Rng, [double]$X, [double]$Y, [double]$W, [double]$H) {
    $base = New-Color $L.Color
    $accent = New-Color $L.Accent
    $motifColor = New-Color $L.MotifColor
    $light = $L.Style -eq 'light'
    $u = [Math]::Min($W, $H)

    # Electronics boxes show the product big in the middle ("hero"); groceries show the names big.
    $hero = @('phone', 'chip', 'gamepad', 'headphones') -contains $L.Motif
    if ($hero) {
        $namesY = 0.6; $motifY = 0.22; $motifH = 0.38
    } else {
        $namesY = 0.23; $motifY = 0.6; $motifH = 0.2
    }

    if ($light) {
        Fill-Gradient $G (New-Color '#FCFAF4') (New-Color '#ECE5D5') $X $Y $W $H
        Fill-RoundRect $G $base ($X + $W * 0.04) ($Y + $H * ($namesY + 0.005)) ($W * 0.92) ($H * 0.37) ($u * 0.06)
    } else {
        Fill-Gradient $G (Get-Shade $base 1.12) (Get-Shade $base 0.62) $X $Y $W $H
    }

    Draw-Motif $G $L.Motif $base $motifColor $Rng $X ($Y + $H * $motifY) $W ($H * $motifH)

    # Brand ribbon.
    $ribbonColor = New-Color '#FFFFFF' 245
    $brandColor = Get-Shade $base 0.8
    if ($light) { $ribbonColor = Get-Shade $base 0.85; $brandColor = New-Color '#FFFFFF' }
    if (-not (Get-IsDark $brandColor) -and -not $light) { $brandColor = New-Color '#1D2B22' }
    Fill-RoundRect $G $ribbonColor ($X + $W * 0.15) ($Y + $H * 0.05) ($W * 0.7) ($H * 0.15) ($H * 0.075)
    Draw-Text $G $L.Brand $true $brandColor ($X + $W * 0.17) ($Y + $H * 0.055) ($W * 0.66) ($H * 0.14)

    # Product names: Kurdish (big), Arabic, English.
    $textColor = New-Color '#FFFFFF'
    if (-not (Get-IsDark $base) -and -not $light) { $textColor = New-Color '#1D2B22' }
    if ($hero) {
        Draw-Text $G $L.NameCkb $true $textColor ($X + $W * 0.05) ($Y + $H * 0.6) ($W * 0.9) ($H * 0.09) 0 $true
        Draw-Text $G $L.NameAr $false $textColor ($X + $W * 0.08) ($Y + $H * 0.69) ($W * 0.84) ($H * 0.06) 0 $true
        Draw-Text $G $L.NameEn $true (Get-Shade $textColor 1.0 230) ($X + $W * 0.1) ($Y + $H * 0.745) ($W * 0.8) ($H * 0.05) 0 $true
    } else {
        Draw-Text $G $L.NameCkb $true $textColor ($X + $W * 0.05) ($Y + $H * 0.235) ($W * 0.9) ($H * 0.18) 0 $true
        Draw-Text $G $L.NameAr $false $textColor ($X + $W * 0.08) ($Y + $H * 0.415) ($W * 0.84) ($H * 0.1) 0 $true
        Draw-Text $G $L.NameEn $true (Get-Shade $textColor 1.0 230) ($X + $W * 0.1) ($Y + $H * 0.515) ($W * 0.8) ($H * 0.075) 0 $true
    }

    # Weight badge.
    Fill-RoundRect $G $accent ($X + $W * 0.3) ($Y + $H * 0.8) ($W * 0.4) ($H * 0.13) ($H * 0.065)
    $badgeText = New-Color '#1D2B22'
    if (Get-IsDark $accent) { $badgeText = New-Color '#FFFFFF' }
    Draw-Text $G $L.Weight $true $badgeText ($X + $W * 0.31) ($Y + $H * 0.805) ($W * 0.38) ($H * 0.12)
}

function Draw-Back($G, $L, [System.Random]$Rng, [double]$X, [double]$Y, [double]$W, [double]$H) {
    $base = New-Color $L.Color
    $u = [Math]::Min($W, $H)
    $bg = Get-Shade $base 1.82
    if ($L.Style -eq 'light') { $bg = New-Color '#F6F1E6' }
    Fill-Gradient $G $bg (Get-Shade $bg 0.93) $X $Y $W $H
    Fill-Rect $G (Get-Shade $base 1.0) $X $Y $W ($H * 0.035)
    Fill-Rect $G (Get-Shade $base 1.0) $X ($Y + $H * 0.965) $W ($H * 0.035)

    $dark = New-Color '#2B2F33'
    Draw-Text $G $L.Brand $true (Get-Shade $base 0.75) ($X + $W * 0.1) ($Y + $H * 0.05) ($W * 0.8) ($H * 0.1)
    Draw-Text $G $L.NameCkb $true $dark ($X + $W * 0.06) ($Y + $H * 0.16) ($W * 0.88) ($H * 0.08)
    Draw-Text $G $L.NameAr $false $dark ($X + $W * 0.06) ($Y + $H * 0.245) ($W * 0.88) ($H * 0.065)
    Draw-Text $G $L.NameEn $false $dark ($X + $W * 0.06) ($Y + $H * 0.31) ($W * 0.88) ($H * 0.055)

    # "Small print" lines (no real text, just the look of it).
    $lineColor = New-Color '#868E96' 200
    $lineH = [Math]::Max(2, $H * 0.012)
    for ($i = 0; $i -lt 9; $i++) {
        $lw = $W * (0.45 + 0.4 * $Rng.NextDouble())
        Fill-RoundRect $G $lineColor ($X + ($W - $lw) / 2) ($Y + $H * (0.39 + $i * 0.026)) $lw $lineH ($lineH / 2)
    }

    # Nutrition table.
    $tx = $X + $W * 0.1; $ty = $Y + $H * 0.63; $tw = $W * 0.8; $th = $H * 0.15
    $pen = New-Object System.Drawing.Pen($dark, [single]([Math]::Max(1.5, $u * 0.006)))
    $G.DrawRectangle($pen, [single]$tx, [single]$ty, [single]$tw, [single]$th)
    for ($i = 1; $i -lt 5; $i++) {
        $ly = $ty + $th * $i / 5
        $G.DrawLine($pen, [single]$tx, [single]$ly, [single]($tx + $tw), [single]$ly)
    }
    $pen.Dispose()
    for ($i = 0; $i -lt 5; $i++) {
        $ly = $ty + $th * ($i + 0.4) / 5
        Fill-Rect $G $lineColor ($tx + $tw * 0.06) $ly ($tw * (0.3 + 0.2 * $Rng.NextDouble())) $lineH
        Fill-Rect $G $lineColor ($tx + $tw * 0.78) $ly ($tw * 0.14) $lineH
    }

    # Barcode (made-up number).
    $bx = $X + $W * 0.22; $by = $Y + $H * 0.81; $bw = $W * 0.56; $bh = $H * 0.13
    Fill-Rect $G (New-Color '#FFFFFF') ($bx - $W * 0.03) ($by - $H * 0.01) ($bw + $W * 0.06) ($bh + $H * 0.02)
    $cursor = $bx
    while ($cursor -lt $bx + $bw) {
        $barW = $bw * (0.008 + 0.018 * $Rng.NextDouble())
        if ($Rng.NextDouble() -lt 0.55) { Fill-Rect $G (New-Color '#111111') $cursor $by $barW ($bh * 0.78) }
        $cursor += $barW + $bw * 0.008
    }
    $digits = '2'
    for ($i = 0; $i -lt 12; $i++) { $digits += [string]$Rng.Next(0, 10) }
    Draw-Text $G $digits $false (New-Color '#111111') $bx ($by + $bh * 0.78) $bw ($bh * 0.22)
}

function Draw-Side($G, $L, [System.Random]$Rng, [double]$X, [double]$Y, [double]$W, [double]$H) {
    Draw-Back $G $L $Rng $X $Y $W $H
}

# ---------- main ----------

$labels = Get-Content -Raw -Encoding UTF8 $Spec | ConvertFrom-Json
$count = 0
foreach ($L in @($labels)) {
    $w = [int]$L.Width; $h = [int]$L.Height
    $bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear((New-Color $L.Color))
    $rng = New-Object System.Random([int]$L.Seed)

    switch ($L.Layout) {
        'wrap' {
            $half = $w / 2
            Draw-Front $g $L (New-Object System.Random([int]$L.Seed)) 0 0 $half $h
            Draw-Front $g $L (New-Object System.Random([int]$L.Seed)) $half 0 $half $h
        }
        'carton' {
            $split = [double]$L.Split
            if ($split -le 0 -or $split -ge 1) { $split = 0.6 }
            Draw-Front $g $L $rng 0 0 ($w * $split) $h
            Draw-Side $g $L $rng ($w * $split) 0 ($w * (1 - $split)) $h
        }
        default {
            $half = $w / 2
            Draw-Front $g $L $rng 0 0 $half $h
            Draw-Back $g $L $rng $half 0 $half $h
        }
    }

    $dir = Split-Path -Parent $L.Out
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
    $bmp.Save($L.Out, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    $count++
}
"Generated $count label(s)."
