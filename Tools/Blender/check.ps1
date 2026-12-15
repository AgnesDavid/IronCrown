# IronCrown / Blender asset check + preview sheet (Windows PowerShell 5.1, ASCII only)
#
#   .\Tools\Blender\check.ps1 -Mode stats -Path Assets\Art\UnitsHD\soldier_idle.fbx
#   .\Tools\Blender\check.ps1 -Mode sheet -Out Build\preview\units.png -Height 1.75 -Azimuth 25 @(
#       "Assets\Art\Samples\KayKitAdventurers\knight.glb",
#       "Assets\Art\UnitsHD\soldier_idle.fbx" )
#
# -Mode stats : per-file tris / verts / bones / clips / materials / bbox  -> JSON + console table
# -Mode sheet : one Cycles render of all models scaled to -Height, side by side (no game window)
#
# Paths are relative to the project root (two levels above this script). Blender is taken from
# -Blender, then $env:BLENDER_EXE, then D:\Blender\*\blender.exe, then Program Files.
# Output defaults go to Build\preview\ (Build\ is gitignored).
#
# NOTE: this script must stay pure ASCII - Windows PowerShell 5.1 reads BOM-less files as ANSI.

param(
    [ValidateSet('stats', 'sheet')]
    [string]$Mode = 'stats',
    [string[]]$Path = @(),
    [string]$Out = '',
    [double]$Height = 1.75,
    [double]$Azimuth = 25,
    [double]$Spacing = 1.0,
    [int]$Columns = 1,
    [string]$Tint = '',
    [double]$Elevation = 20,
    [string[]]$Label = @(),
    [string]$Blender = '',
    [switch]$Raw
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$scriptDir = Join-Path $root 'Tools\Blender'

function Fail([string]$msg) {
    Write-Host "ERROR: $msg" -ForegroundColor Red
    exit 2
}

# --- find blender -------------------------------------------------------------------------
if ($Blender -eq '') {
    if ($env:BLENDER_EXE -and (Test-Path $env:BLENDER_EXE)) {
        $Blender = $env:BLENDER_EXE
    }
}
if ($Blender -eq '') {
    $cand = Get-ChildItem 'D:\Blender' -Filter 'blender.exe' -Recurse -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($cand) { $Blender = $cand.FullName }
}
if ($Blender -eq '') {
    $cand = Get-ChildItem 'C:\Program Files\Blender Foundation' -Filter 'blender.exe' -Recurse -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($cand) { $Blender = $cand.FullName }
}
if (!(Test-Path $Blender)) { Fail 'blender.exe not found; pass -Blender <path> or set $env:BLENDER_EXE' }

# --- resolve inputs -----------------------------------------------------------------------
# powershell.exe -File passes everything as one string, so ';' is also accepted as a separator:
#   -Path "a.glb;b.fbx"      (same as -Path a.glb,b.fbx when running the script directly)
$Path = @($Path | ForEach-Object { $_ -split ';' } | Where-Object { $_.Trim() -ne '' })
$Label = @($Label | ForEach-Object { $_ -split ';' } | Where-Object { $_.Trim() -ne '' })
if ($Path.Count -eq 0) { Fail 'no -Path given' }
$abs = @()
foreach ($p in $Path) {
    if (![IO.Path]::IsPathRooted($p)) { $p = Join-Path $root $p }
    if (!(Test-Path $p)) { Fail "missing file: $p" }
    $abs += (Resolve-Path $p).Path
}

$previewDir = Join-Path $root 'Build\preview'
if (!(Test-Path $previewDir)) { New-Item -ItemType Directory -Path $previewDir | Out-Null }

# --- run ----------------------------------------------------------------------------------
# Blender prints the whole importer conversation on stderr; keep it in a log file and echo only
# the lines this pipeline owns, so a 5-asset check stays readable.
$sw = [Diagnostics.Stopwatch]::StartNew()
$logFile = Join-Path $previewDir 'blender.log'

# native stderr must not become a terminating error under -ErrorActionPreference Stop
function Invoke-Blender([string]$log) {
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $Blender @script:blenderArgs *> $log }
    finally { $ErrorActionPreference = $prev }
    $script:blenderCode = $LASTEXITCODE
}

if ($Mode -eq 'stats') {
    if ($Out -eq '') { $Out = Join-Path $previewDir 'stats.json' }
    elseif (![IO.Path]::IsPathRooted($Out)) { $Out = Join-Path $root $Out }
    Write-Host "blender : $Blender"
    Write-Host "output  : $Out"
    $script:blenderArgs = @('-b', '--factory-startup', '--python', (Join-Path $scriptDir 'probe.py'), '--', $Out) + $abs
    Invoke-Blender -log $logFile
} else {
    if ($Out -eq '') { $Out = Join-Path $previewDir 'sheet.png' }
    elseif (![IO.Path]::IsPathRooted($Out)) { $Out = Join-Path $root $Out }

    # labels must be ASCII (Blender's built-in font has no CJK glyphs)
    $items = @()
    $n = 0
    foreach ($p in $abs) {
        if ($Label.Count -gt $n) { $ascii = $Label[$n] }
        else {
            $name = [IO.Path]::GetFileNameWithoutExtension($p)
            $ascii = ($name -replace '[^\x20-\x7E]', '')
            if ($ascii.Trim() -eq '') { $ascii = "asset$($n + 1)" }
        }
        $n++
        $items += ('{0}|{1}|{2}' -f $p, $Height, $ascii)
    }

    Write-Host "blender : $Blender"
    Write-Host "output  : $Out"
    if ($Tint -eq '') { $Tint = '-' }
    $script:blenderArgs = @('-b', '--factory-startup', '--python', (Join-Path $scriptDir 'preview.py'), '--',
                            $Out, $Azimuth, $Spacing, $Columns, $Tint, $Elevation) + $items
    Invoke-Blender -log $logFile
}

$code = $script:blenderCode
$lines = @(Get-Content $logFile -ErrorAction SilentlyContinue)

if ($Raw) {
    $lines | ForEach-Object { Write-Host $_ }
} else {
    $lines | Where-Object { $_ -match '^(PROBE|PLACED|SKIP|RENDERED|NOTE|FAIL|PROBE-DONE|Traceback)' } |
        ForEach-Object { Write-Host $_ }

    $errs = @($lines | Where-Object {
        ($_ -match 'Error:|Exception|Segmentation') -and ($_ -notmatch 'CategoryInfo|FullyQualifiedErrorId|RemoteException')
    } | Select-Object -First 8)
    if ($errs.Count -gt 0) {
        Write-Host '--- blender reported ---'
        $errs | ForEach-Object { Write-Host $_ }
    }
}

$secs = [int]$sw.Elapsed.TotalSeconds
Write-Host ("done in {0}s, exit={1}  (log: {2})" -f $secs, $code, $logFile)
exit $code
