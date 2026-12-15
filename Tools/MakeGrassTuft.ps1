# IronCrown / generate the grass-tuft cutout texture (128x128 RGBA, transparent)
#
#   powershell -ExecutionPolicy Bypass -File Tools\MakeGrassTuft.ps1
#
# Why generated instead of downloaded: Poly Haven only ships scanned *surfaces*,
# not billboard foliage. A tuft is ~16 tapered blades on a transparent card; drawing
# them procedurally keeps the repo free of licensed art and gives a texture whose
# alpha cuts cleanly (no grey fringe) for the cutout material.
#
# Keep this file pure ASCII.
param(
    [string]$Out = "",
    [int]$Size = 128,
    [int]$Seed = 20261214
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if ([string]::IsNullOrEmpty($Out)) {
    $Out = Join-Path $root "Assets\Resources\Textures\grass_tuft.png"
}

$rnd = New-Object System.Random $Seed
$bmp = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::FromArgb(0, 0, 0, 0))

$blades = 17
for ($i = 0; $i -lt $blades; $i++) {
    $baseX = $Size * (0.10 + 0.80 * $rnd.NextDouble())
    $height = $Size * (0.55 + 0.42 * $rnd.NextDouble())
    $lean = ($rnd.NextDouble() - 0.5) * $Size * 0.34
    $width = $Size * (0.022 + 0.016 * $rnd.NextDouble())

    $tipX = $baseX + $lean
    $tipY = $Size - $height
    $midX = $baseX + $lean * 0.35
    $midY = $Size - $height * 0.55

    # darker at the root, lighter at the tip -- reads as volume at RTS zoom
    $t = $rnd.NextDouble()
    $r = [int](58 + 52 * $t)
    $gr = [int](92 + 58 * $t)
    $b = [int](34 + 30 * $t)
    $col = [System.Drawing.Color]::FromArgb(255, $r, $gr, $b)
    $brush = New-Object System.Drawing.SolidBrush $col

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pts = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new([single]($baseX - $width), [single]$Size),
        [System.Drawing.PointF]::new([single]($midX - $width * 0.55), [single]$midY),
        [System.Drawing.PointF]::new([single]$tipX, [single]$tipY),
        [System.Drawing.PointF]::new([single]($midX + $width * 0.55), [single]$midY),
        [System.Drawing.PointF]::new([single]($baseX + $width), [single]$Size)
    )
    $path.AddPolygon($pts)
    $g.FillPath($brush, $path)
    $path.Dispose(); $brush.Dispose()
}

$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output ("GRASS|" + $Out + "|" + (Get-Item $Out).Length)
