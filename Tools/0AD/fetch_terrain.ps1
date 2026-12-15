# Fetch 0 A.D. temperate terrain albedo textures (CC-BY-SA 3.0, same bucket as the
# unit/tree art this project already uses) and downscale them for the ground.
#
#   powershell -ExecutionPolicy Bypass -File Tools\0AD\fetch_terrain.ps1
#
# Why 0 A.D. instead of Poly Haven photoscans: their terrain set is authored for
# RTS ground -- tileable, evenly lit, no baked shadows or specular hotspots, and
# it is what the same game's units/trees were designed to sit on. The source PNGs
# are 2k and 6-11 MB each, so they are resized to 512 here.
#
# Output names match what BattleBootstrap loads (ground_*), so the code does not
# need to know where the texture came from.
#
# Keep this file pure ASCII.
param(
    [string]$Project = "",
    [int]$Size = 512
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
Add-Type -AssemblyName System.Drawing

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $here)
if ([string]::IsNullOrEmpty($Project)) { $Project = $root }

$dest = Join-Path $Project "Assets\Resources\Textures"
$tmp = Join-Path $Project "Build\tmp\terrains"
New-Item -ItemType Directory -Force -Path $dest, $tmp | Out-Null

$base = "https://cdn.jsdelivr.net/gh/0ad/0ad@master/binaries/data/mods/public/art/textures/terrain/types/temperate/"
$map = @(
    @{ src = "grass_01.png";        dst = "ground_grass_ground.png" },
    @{ src = "cliff_01.png";        dst = "ground_dark_rock.png" },
    @{ src = "forestfloor_003.png"; dst = "ground_forest_floor.png" },
    @{ src = "mud_01.png";          dst = "ground_brown_mud_02.png" },
    @{ src = "grass_dirt_01.png";   dst = "ground_dirt.png" }
)

foreach ($m in $map) {
    $raw = Join-Path $tmp $m.src
    if (-not (Test-Path $raw) -or (Get-Item $raw).Length -lt 100000) {
        # curl.exe is more tolerant than Invoke-WebRequest with the big CDN files
        for ($i = 1; $i -le 3; $i++) {
            if (Test-Path $raw) { Remove-Item $raw -Force }
            & curl.exe -sS -L --max-time 600 -o $raw ($base + $m.src)
            if ((Test-Path $raw) -and (Get-Item $raw).Length -gt 100000) { break }
            Write-Output ("  retry " + $i + " " + $m.src)
            Start-Sleep -Seconds 2
        }
    }
    if (-not (Test-Path $raw) -or (Get-Item $raw).Length -lt 100000) {
        Write-Output ("FAIL|" + $m.src)
        continue
    }

    $img = [System.Drawing.Image]::FromFile($raw)
    $bmp = New-Object System.Drawing.Bitmap $Size, $Size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($img, 0, 0, $Size, $Size)
    $outPath = Join-Path $dest $m.dst
    $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose(); $img.Dispose()
    Write-Output ("OK|" + $m.src + " -> " + $m.dst + "|" + $Size + "|" + [int]((Get-Item $outPath).Length / 1024) + "KB")
}
