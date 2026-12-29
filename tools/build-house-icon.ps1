#requires -Version 5.1
# Rebuild the Windows icon with built-in .NET drawing only.
[CmdletBinding()]
param(
    [string]$House,
    [string]$Output,
    [string]$Preview
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing,PresentationCore,WindowsBase
$folder = Join-Path (Split-Path -Parent $PSScriptRoot) 'assets_v2\house'
if (!$House) {$House = Join-Path $folder 'house.png'}
if (!$Output) {$Output = Join-Path $folder 'house.ico'}
$House = (Resolve-Path -LiteralPath $House).ProviderPath
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ($Preview) {$Preview = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Preview)}
if ([IO.Path]::GetExtension($Output) -ine '.ico' -or
    ($Preview -and ([IO.Path]::GetExtension($Preview) -ine '.png' -or $Preview -eq $House))) {
    throw 'Expected an .ico destination and a separate optional .png preview.'
}

function Get-NestColor([string]$Hex) {
    [Drawing.ColorTranslator]::FromHtml('#'+$Hex)
}
function Write-NestShape($G, [string]$Fill, [string]$Stroke, [float]$Width, [float[]]$XY) {
    $points = for ($i=0; $i -lt $XY.Length; $i+=2) {[Drawing.PointF]::new($XY[$i],$XY[$i+1])}
    $brush = [Drawing.SolidBrush]::new((Get-NestColor $Fill))
    try {$G.FillPolygon($brush,[Drawing.PointF[]]$points)} finally {$brush.Dispose()}
    if ($Width -gt 0) {
        $pen = [Drawing.Pen]::new((Get-NestColor $Stroke),$Width)
        try {
            $pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
            $G.DrawPolygon($pen,[Drawing.PointF[]]$points)
        } finally {$pen.Dispose()}
    }
}
function Write-NestMini($G,[int]$Edge) {
    $G.ScaleTransform(($Edge/100.0),($Edge/100.0))
    $fine = $Edge -ge 32
    $ink = '392F67'
    $line = if ($fine) {3.3} else {5.5}
    Write-NestShape $G 'FFEAC5' $ink $line (12,43,88,43,88,87,83,92,17,92,12,87)
    Write-NestShape $G 'FCB971' '' 0 (15,82,85,82,85,89,15,89)
    # Door and two windows. Retain legibility at an actual sixteen pixels.
    if ($fine) {
        foreach ($x in 19,70) {
            Write-NestShape $G 'FFCD55' 'BA6737' 2 ( $x,77,$x,64,($x+3),61,($x+8),61,($x+11),64,($x+11),77 )
            Write-NestShape $G 'FFF8C6' '' 0 ( ($x+3),72,($x+3),65,($x+8),65,($x+8),72 )
        }
    }
    Write-NestShape $G '454DA0' '764656' $line (35,90,35,65,38,58,44,54,56,54,62,58,65,65,65,90)
    Write-NestShape $G '5D59B7' $ink $line (4,47,10,36,37,12,50,7,63,12,90,36,96,47,94,51,71,49,50,46,29,49,6,51)
    Write-NestShape $G '9E9AFF' '' 0 (11,41,37,16,50,11,63,16,89,41,61,28,40,28)
    Write-NestShape $G 'B4DEFF' '' 0 (9,44,33,42,50,38,67,42,91,44,91,48,70,46,50,43,30,46,9,48)
    if ($fine) {
        Write-NestShape $G 'FFD6E2' $ink 2.7 (31,36,23,10,45,21,55,21,77,10,69,36)
        Write-NestShape $G 'F290B5' '' 0 (32,33,28,16,43,24,57,24,72,16,68,33)
        Write-NestShape $G 'FFEDCC' 'A85F42' 2.5 (33,41,37,30,50,16,63,30,67,41)
        $G.FillEllipse([Drawing.Brushes]::Orange,44,26,12,12)
        $G.FillEllipse([Drawing.Brushes]::LightYellow,46,28,8,8)
        Write-NestShape $G 'FFDB53' 'F9A63D' 1 (50,59,54,66,62,67,56,73,57,81,50,77,43,81,44,73,38,67,46,66)
        Write-NestShape $G 'FFE2CB' '744767' 2.8 (32,88,68,88,71,95,29,95)
    }
}
function New-NestFrame($Source,[int]$Edge) {
    $bitmap = [Drawing.Bitmap]::new($Edge,$Edge,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        if ($Edge -le 48) {Write-NestMini $g $Edge}
        else {$g.DrawImage($Source,[Drawing.Rectangle]::new(0,0,$Edge,$Edge))}
        return $bitmap
    } catch {$bitmap.Dispose();throw} finally {$g.Dispose()}
}

# DIB for small shell/tray icons. Directory dimensions describe just the
# color bitmap; the DIB header counts both the color and the AND mask.
function Get-NestFrameBytes($Bitmap) {
    $n = $Bitmap.Width
    $memory = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($memory)
    try {
        # Only the largest entry uses PNG. Some versions of Framework
        # Icon.ToBitmap treat 128px PNG entries as raw DIBs.
        if ($n -eq 256) {$Bitmap.Save($memory,[Drawing.Imaging.ImageFormat]::Png)}
        else {
            $writer.Write([int]40);$writer.Write([int]$n);$writer.Write([int](2*$n))
            $writer.Write([int16]1);$writer.Write([int16]32)
            $writer.Write([byte[]]::new(24))
            $row = [byte[]]::new(4*$n)
            $maskStride = [int](4*[math]::Ceiling($n/32.0))
            $mask = [byte[]]::new($maskStride*$n)
            $data = $Bitmap.LockBits([Drawing.Rectangle]::new(0,0,$n,$n),
                [Drawing.Imaging.ImageLockMode]::ReadOnly,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
            try {
                for ($y=0;$y -lt $n;$y++) {
                    $ptr = [IntPtr]::Add($data.Scan0,($n-1-$y)*$data.Stride)
                    [Runtime.InteropServices.Marshal]::Copy($ptr,$row,0,$row.Length)
                    $writer.Write($row)
                    for ($x=0;$x -lt $n;$x++) {
                        if (!$row[4*$x+3]) {
                            $at = $y*$maskStride+($x -shr 3)
                            $mask[$at] = $mask[$at] -bor (128 -shr ($x -band 7))
                        }
                    }
                }
            } finally {$Bitmap.UnlockBits($data)}
            $writer.Write($mask)
        }
        return ,$memory.ToArray()
    } finally {$writer.Dispose();$memory.Dispose()}
}

$sizes = @(16,20,24,32,40,48,64,80,96,128,256)
$frames = @{}
$source = [Drawing.Bitmap]::new($House)
$bytes = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($bytes)
try {
    if ($source.Width -ne $source.Height -or $source.Width -lt 256) {throw 'Expected square house master >= 256 px.'}
    $writer.Write([int16]0);$writer.Write([int16]1);$writer.Write([int16]$sizes.Count)
    $pos = 6+16*$sizes.Count
    foreach ($n in $sizes) {
        $frame = New-NestFrame $source $n
        try {$frames[$n] = Get-NestFrameBytes $frame} finally {$frame.Dispose()}
        $writer.Write([byte]($n%256));$writer.Write([byte]($n%256));$writer.Write([int16]0)
        $writer.Write([int16]1);$writer.Write([int16]32)
        $writer.Write([int]$frames[$n].Length);$writer.Write([int]$pos)
        $pos += $frames[$n].Length
    }
    foreach ($n in $sizes) {$writer.Write([byte[]]$frames[$n])}
    if ($pos -ne $bytes.Length) {throw 'Invalid icon directory.'}
    $iconBytes = $bytes.ToArray()
} finally {$source.Dispose();$writer.Dispose();$bytes.Dispose()}

# Read back the actual ICO, including the tiny simplified variants.
$sheet = $g = $font = $format = $null
try {
    if ($Preview) {
        $width = 48
        foreach ($n in $sizes) {$width += [Math]::Max(65,($n+28))}
        $sheet = [Drawing.Bitmap]::new($width,640)
        $g = [Drawing.Graphics]::FromImage($sheet)
        $g.Clear((Get-NestColor 'F6F6FE'))
        $dark = [Drawing.SolidBrush]::new((Get-NestColor '272438'))
        try {$g.FillRectangle($dark,0,320,$width,320)} finally {$dark.Dispose()}
        $format = [Drawing.StringFormat]::new()
        $format.Alignment = [Drawing.StringAlignment]::Center
        $font = [Drawing.Font]::new('Segoe UI',14,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
        $g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $x = 24
    }
    $inputStream = [IO.MemoryStream]::new($iconBytes,$false)
    try {
        $decoded = [Windows.Media.Imaging.IconBitmapDecoder]::new($inputStream,
            [Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,
            [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
    } finally {$inputStream.Dispose()}
    if ($decoded.Frames.Count -ne $sizes.Count) {throw 'Icon frame count changed.'}
    foreach ($n in $sizes) {
        $stream = [IO.MemoryStream]::new()
        $tile = $null
        try {
            $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
            $matchesBySize = @($decoded.Frames | Where-Object {$_.PixelWidth -eq $n})
            if ($matchesBySize.Count -ne 1) {throw "Unexpected entries for $n px"}
            $png.Frames.Add($matchesBySize[0])
            $png.Save($stream)
            $stream.Position = 0
            $tile = [Drawing.Bitmap]::new($stream)
            if ($tile.Width -ne $n -or $tile.Height -ne $n -or $tile.GetPixel(0,0).A -ne 0 -or
                $tile.GetPixel(($n/2),($n/2)).A -lt 190) {throw "Invalid icon at $n px ($($tile.Width), $($tile.Height), $($tile.GetPixel(0,0).A))"}
            if ($Preview) {
                $slot = [Math]::Max(65,($n+28))
                $mid = $x+[int][Math]::Floor($slot/2)
                foreach ($y in 0,320) {
                    $g.DrawImageUnscaled($tile,($mid-$n/2),($y+144-$n/2))
                    $label = if ($y) {[Drawing.Brushes]::Lavender} else {[Drawing.Brushes]::DarkSlateBlue}
                    $g.DrawString("$n px",$font,$label,[Drawing.PointF]::new($mid,($y+281)),$format)
                }
                $x += $slot
            }
        } finally {
            if ($tile) {$tile.Dispose()}
            $stream.Dispose()
        }
    }
    [IO.File]::WriteAllBytes($Output,$iconBytes)
    if ($Preview) {$sheet.Save($Preview,[Drawing.Imaging.ImageFormat]::Png)}
} finally {
    foreach ($resource in @($g,$sheet,$font,$format)) {if ($null -ne $resource) {$resource.Dispose()}}
}
Write-Output "Verified $($sizes.Count) icon sizes in $Output"
