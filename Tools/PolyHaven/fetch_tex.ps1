# IronCrown / Poly Haven terrain albedo fetcher (CC0)
#
#   powershell -ExecutionPolicy Bypass -File Tools\PolyHaven\fetch_tex.ps1 -Ids grass_ground,dirt -Out Build\tmp\tex
#
# Downloads the 1k JPG diffuse for each texture id and **downscales to 512** (the
# terrain tiles it every ~2 m, so 1k is wasted memory and build size), writing
# Assets\Resources\Textures\ground_<id>.png. Diffuse[res] nests the real payload
# under a format key (jpg/png/exr), unlike the model API.
#
# Keep this file pure ASCII.
param(
    # comma separated: "grass_ground,dirt" -- `powershell -File` cannot pass real
    # arrays, so the list always arrives as one string.
    [Parameter(Mandatory = $true)][string]$Ids,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [int]$Size = 512,
    [string]$NamePrefix = "ground_"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
Add-Type -AssemblyName System.Drawing

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

foreach ($id in ($Ids -split ',')) {
    $id = $id.Trim()
    if ($id -eq "") { continue }
    $api = "https://api.polyhaven.com/files/$id"
    $json = (Invoke-WebRequest -Uri $api -UseBasicParsing -TimeoutSec 90).Content | ConvertFrom-Json
    $entry = $json.Diffuse.'1k'
    if ($entry -and -not $entry.url -and $entry.jpg) { $entry = $entry.jpg }
    if (-not $entry -or -not $entry.url) { Write-Output "FAIL|no diffuse 1k for $id"; continue }

    $tmp = Join-Path $env:TEMP ("ph_" + $id + ".jpg")
    Invoke-WebRequest -Uri $entry.url -OutFile $tmp -UseBasicParsing -TimeoutSec 300

    $img = [System.Drawing.Image]::FromFile($tmp)
    $bmp = New-Object System.Drawing.Bitmap $Size, $Size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($img, 0, 0, $Size, $Size)
    $dst = Join-Path $OutDir ($NamePrefix + $id + ".png")
    $bmp.Save($dst, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose(); $img.Dispose()
    Remove-Item $tmp -Force
    Write-Output ("OK|" + $id + "|" + $Size + "x" + $Size + "|" + (Get-Item $dst).Length)
}
