# Snapshot backup for this project (no Git required).
#
# Why ASCII-only: Windows PowerShell 5.1 reads BOM-less .ps1 files as ANSI, so any
# Chinese literal in a script turns into mojibake and breaks the parser. Keep this
# file ASCII. Chinese explanation lives in README.md / docs.
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Backup.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Backup.ps1 -Keep 20
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Backup.ps1 -WhatIfList
#
# Output goes to <project>\backups\. Unity does not import that folder (it only reads Assets\).

param(
    [int]$Keep = 10,
    [switch]$WhatIfList
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $root 'Assets'))) {
    throw "Assets folder not found under $root - run this from the project's Tools directory"
}

$outDir = Join-Path $root 'backups'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'

# Source, docs, project settings. Library / Logs / Temp / obj / Tools build output are all regenerable.
$include = @(
    'Assets', 'docs', 'ProjectSettings', 'Packages', 'README.md', 'AGENTS.md',
    'Tools\Backup.ps1', 'Tools\Clean.ps1', 'Tools\SimBench'
)

if ($WhatIfList) {
    foreach ($item in $include) {
        $src = Join-Path $root $item
        if (-not (Test-Path $src)) { continue }
        $stat = Get-ChildItem $src -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum
        "{0,-16} {1,5} files {2,8:N2} MB" -f $item, $stat.Count, ($stat.Sum / 1MB)
    }
    return
}

$staging = Join-Path ([IO.Path]::GetTempPath()) ("ironcrown-backup-" + $stamp)
New-Item -ItemType Directory -Path $staging -Force | Out-Null

try {
    foreach ($item in $include) {
        $src = Join-Path $root $item
        if (-not (Test-Path $src)) { continue }

        $dst = Join-Path $staging $item
        $parent = Split-Path -Parent $dst
        if (-not (Test-Path $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }

        if ((Get-Item $src).PSIsContainer) {
            Copy-Item $src $dst -Recurse -Force
        } else {
            Copy-Item $src $dst -Force
        }
    }

    # Drop generated junk from the copy.
    foreach ($pattern in @('*.csproj', '*.sln', 'obj', 'bin')) {
        Get-ChildItem $staging -Recurse -Include $pattern -ErrorAction SilentlyContinue |
            Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    }

    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
    $zip = Join-Path $outDir ("ironcrown-" + $stamp + ".zip")

    Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip -CompressionLevel Optimal

    "Backup written: {0} ({1:N2} MB)" -f $zip, ((Get-Item $zip).Length / 1MB)

    # Rotation: keep the newest $Keep archives.
    $old = Get-ChildItem $outDir -Filter 'ironcrown-*.zip' | Sort-Object LastWriteTime -Descending
    if ($old.Count -gt $Keep) {
        $old | Select-Object -Skip $Keep | ForEach-Object {
            Remove-Item $_.FullName -Force
            "Removed old backup: " + $_.Name
        }
    }

    $total = Get-ChildItem $outDir -Filter 'ironcrown-*.zip' | Measure-Object Length -Sum
    "Backups now: {0} files, {1:N1} MB total" -f $total.Count, ($total.Sum / 1MB)
}
finally {
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue }
}
