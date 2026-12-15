# IronCrown / Poly Haven model fetcher (CC0)
#
#   powershell -ExecutionPolicy Bypass -File Tools\PolyHaven\fetch.ps1 -Id boulder_01 -Res 1k -Out temp\ph\boulder_01
#
# Poly Haven files API returns, per asset, a dict of formats; each format has
# resolution keys ("1k".."8k") whose value carries the main file url plus an
# "include" dict of side files (the .bin and the textures/ folder). We mirror
# the include paths relative to the target dir so the .gltf resolves them.
#
# Everything here is CC0 (Poly Haven license). Keep this file pure ASCII.
param(
    [Parameter(Mandatory = $true)][string]$Id,
    [string]$Res = "1k",
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Format = "gltf"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

New-Item -ItemType Directory -Force -Path $Out | Out-Null

$api = "https://api.polyhaven.com/files/$Id"
Write-Output "GET $api"
$json = (Invoke-WebRequest -Uri $api -UseBasicParsing -TimeoutSec 90).Content | ConvertFrom-Json

$fmt = $json.$Format
if (-not $fmt) { Write-Output "FAIL|no format '$Format' for $Id"; exit 1 }
$entry = $fmt.$Res
if (-not $entry) { Write-Output "FAIL|no resolution '$Res' for $Id"; exit 1 }
# The API nests the real payload one level deeper under the format name
# ({"gltf":{"1k":{"gltf":{url,size,include}}}}); support both shapes.
if (-not $entry.url -and $entry.$Format) { $entry = $entry.$Format }
if (-not $entry.url) { Write-Output ("FAIL|entry has no url: " + ($entry.PSObject.Properties.Name -join ',')); exit 1 }

$mainName = [IO.Path]::GetFileName(($entry.url -split '\?')[0])
if ($mainName -eq "") { $mainName = "$Id.$Format" }
$mainPath = Join-Path $Out $mainName
Invoke-WebRequest -Uri $entry.url -OutFile $mainPath -UseBasicParsing -TimeoutSec 300
Write-Output ("MAIN|" + $mainName + "|" + (Get-Item $mainPath).Length)

if ($entry.include) {
    foreach ($p in $entry.include.PSObject.Properties) {
        $rel = $p.Name -replace '/', '\'
        $dst = Join-Path $Out $rel
        $dir = Split-Path -Parent $dst
        if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        if (Test-Path $dst) { Write-Output ("SKIP|" + $rel); continue }
        Invoke-WebRequest -Uri $p.Value.url -OutFile $dst -UseBasicParsing -TimeoutSec 300
        Write-Output ("INC|" + $rel + "|" + (Get-Item $dst).Length)
    }
}
Write-Output ("DONE|" + $Out)
