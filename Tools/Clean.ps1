# Clean regenerable caches. Never touches Assets / docs / ProjectSettings / Packages / backups.
#
# ASCII-only on purpose: Windows PowerShell 5.1 parses BOM-less .ps1 as ANSI, and Chinese
# literals would break the parser (this project got bitten twice). Explanations live in README.
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Clean.ps1            # report only
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Clean.ps1 -Apply     # actually delete

param([switch]$Apply)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $root 'Assets'))) {
    throw "Assets folder not found under $root - run this from the project's Tools directory"
}

$running = Get-Process -Name Tuanjie, IronCrown -ErrorAction SilentlyContinue
if ($Apply -and $running) {
    "A Tuanjie/IronCrown process is running: {0}. Close it first." -f (($running | ForEach-Object { $_.ProcessName + ':' + $_.Id }) -join ', ')
    exit 1
}

$targets = @(
    @{ Name = 'Library'; Keep = $false; Note = 'Unity import cache, rebuilt on next open (largest)' },
    @{ Name = 'Logs';    Keep = $false; Note = 'editor logs' },
    @{ Name = 'Temp';    Keep = $false; Note = 'temporary files' },
    @{ Name = 'obj';     Keep = $false; Note = 'C# intermediate output' },
    @{ Name = 'backups'; Keep = $true;  Note = 'snapshots - kept, use Backup.ps1 -Keep to trim' }
)

$rows = @()
foreach ($t in $targets) {
    $path = Join-Path $root $t.Name
    if (-not (Test-Path $path)) { continue }
    $stat = Get-ChildItem $path -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum
    $rows += [pscustomobject]@{
        Name  = $t.Name
        MB    = [math]::Round($stat.Sum / 1MB, 1)
        Files = $stat.Count
        Note  = $t.Note
        Keep  = $t.Keep
    }
}

$looseLogs = Get-ChildItem $root -File -Filter '*.log' -ErrorAction SilentlyContinue
if ($looseLogs) {
    $rows += [pscustomobject]@{
        Name  = '*.log (root)'
        MB    = [math]::Round((($looseLogs | Measure-Object Length -Sum).Sum) / 1MB, 2)
        Files = $looseLogs.Count
        Note  = 'compile / self-check logs'
        Keep  = $false
    }
}

$rows | Format-Table Name, MB, Files, Note -AutoSize | Out-String | Write-Output

$driveLetter = ([IO.Path]::GetPathRoot($root)).TrimEnd('\').TrimEnd(':')
$free = [math]::Round((Get-PSDrive $driveLetter).Free / 1GB, 1)
"Free space on ${driveLetter}: $free GB"

if (-not $Apply) {
    "(report only - add -Apply to delete)"
    return
}

$freed = 0
foreach ($t in $targets) {
    if ($t.Keep) { continue }
    $path = Join-Path $root $t.Name
    if (-not (Test-Path $path)) { continue }

    $stat = Get-ChildItem $path -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum
    Remove-Item $path -Recurse -Force -ErrorAction SilentlyContinue
    if (-not (Test-Path $path)) {
        $freed += $stat.Sum
        "Deleted: " + $t.Name
    } else {
        "Could not delete (in use?): " + $t.Name
    }
}

foreach ($f in $looseLogs) {
    Remove-Item $f.FullName -Force -ErrorAction SilentlyContinue
    $freed += $f.Length
}

"Freed {0:N1} MB. Library will be rebuilt on the next editor launch (first open will be slower)." -f ($freed / 1MB)
