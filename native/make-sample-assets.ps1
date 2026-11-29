Add-Type -AssemblyName System.Drawing
$root = "C:\Users\36213\Desktop\GALGAME\projects\galdemo"
$bg = Join-Path $root "assets\bg"
$chara = Join-Path $root "assets\chara"
$bgm = Join-Path $root "assets\bgm"
$se = Join-Path $root "assets\se"
New-Item -ItemType Directory -Force $bg,$chara,$bgm,$se | Out-Null

function New-Bg([string]$path, [string]$top, [string]$bottom, [string]$accent) {
    $bmp = New-Object System.Drawing.Bitmap 1920,1080
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $rect = New-Object System.Drawing.Rectangle 0,0,1920,1080
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,([System.Drawing.ColorTranslator]::FromHtml($top)),([System.Drawing.ColorTranslator]::FromHtml($bottom)),90
    $g.FillRectangle($brush,$rect)
    $glow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(38,[System.Drawing.ColorTranslator]::FromHtml($accent)))
    $g.FillEllipse($glow,250,120,900,700)
    $g.FillEllipse($glow,1050,450,700,500)
    $linePen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(32,255,255,255)),2
    for($i=0;$i -lt 12;$i++){ $g.DrawLine($linePen,0,120+$i*70,1920,40+$i*70) }
    $g.Dispose()
    $bmp.Save($path,[System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

New-Bg (Join-Path $bg "school.png") "#F7C9A8" "#6E7FB8" "#FFD9A0"
New-Bg (Join-Path $bg "room.png") "#2B2030" "#0D1019" "#C77B9B"
New-Bg (Join-Path $bg "night.png") "#080D22" "#101B3C" "#6E8BFF"

function New-Sprite([string]$path, [string]$hair, [string]$dress) {
    $bmp = New-Object System.Drawing.Bitmap 720,1100
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $skin = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,255,224,207))
    $hairBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($hair))
    $dressBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($dress))
    $shadow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(70,0,0,0))
    $g.FillEllipse($shadow,150,1010,420,60)
    $g.FillEllipse($hairBrush,170,90,380,420)
    $g.FillEllipse($skin,220,170,280,300)
    $g.FillPie($hairBrush,190,95,340,190,180,180)
    $g.FillRectangle($skin,320,420,80,70)
    $g.FillPolygon($dressBrush,[System.Drawing.Point[]]@((New-Object System.Drawing.Point 180,500),(New-Object System.Drawing.Point 540,500),(New-Object System.Drawing.Point 650,1030),(New-Object System.Drawing.Point 70,1030)))
    $g.FillEllipse($dressBrush,260,470,200,80)
    $eye = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,60,80,110))
    $g.FillEllipse($eye,285,290,26,34)
    $g.FillEllipse($eye,405,290,26,34)
    $g.Dispose()
    $bmp.Save($path,[System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

New-Sprite (Join-Path $chara "hina.png") "#C9D6F2" "#E8B4C8"
New-Sprite (Join-Path $chara "hina_smile.png") "#C9D6F2" "#F3C7D8"
New-Sprite (Join-Path $chara "yuma.png") "#3B4A66" "#5B6FA8"

Write-Host "generated backgrounds and sprites"
