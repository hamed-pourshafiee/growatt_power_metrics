# Builds windows/src/PowerMeter.App/Assets/PowerMeter.ico from docs/icon.png (the macOS app's
# icon, 256 px) at 16, 20, 24, 32, 40, 48, 64 and 256 px: the sizes Explorer, the taskbar and the
# Start menu ask for at 100-250 % display scaling. Each size is stored as PNG, which every
# supported Windows reads. Run it again whenever docs/icon.png changes:
#   powershell -ExecutionPolicy Bypass -File windows\scripts\make-ico.ps1
param(
    [string]$Source = (Join-Path $PSScriptRoot '..\..\docs\icon.png'),
    [string]$Target = (Join-Path $PSScriptRoot '..\src\PowerMeter.App\Assets\PowerMeter.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$original = [System.Drawing.Image]::FromFile((Resolve-Path $Source).ProviderPath)
$images = foreach ($size in $sizes) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $graphics.DrawImage($original, 0, 0, $size, $size)
    $graphics.Dispose()
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    , $stream.ToArray()
}
$original.Dispose()

# ICONDIR, then one ICONDIRENTRY per image, then the PNG bytes in the same order.
$out = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter $out
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $edge = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }   # 0 means 256
    $writer.Write([byte]$edge); $writer.Write([byte]$edge)
    $writer.Write([byte]0); $writer.Write([byte]0)                # palette size, reserved
    $writer.Write([uint16]1); $writer.Write([uint16]32)           # planes, bits per pixel
    $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write($image) }
$writer.Flush()
[System.IO.File]::WriteAllBytes([System.IO.Path]::GetFullPath($Target), $out.ToArray())
"Wrote $Target ($($out.Length) bytes, sizes $($sizes -join ', '))"
