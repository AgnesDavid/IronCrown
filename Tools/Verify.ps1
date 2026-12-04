# Verify a build against Build\SHA256SUMS.txt (recompute SHA-256 for every file).
#
# Why: the game ships with a manifest; anyone who receives the folder can confirm
# "these files are the ones that were built" (integrity) even without a code-signing
# certificate (which would prove *who* built them).
#
# NOTE: keep this file pure ASCII. Windows PowerShell 5.1 reads BOM-less scripts as
# ANSI(GBK), so Chinese text here turns into mojibake and can break the parser.
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Verify.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Verify.ps1 -Dir D:\path\to\Build
param(
    [string]$Dir = ""
)

$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
if ([string]::IsNullOrEmpty($Dir)) { $Dir = Join-Path $root "Build" }

$manifest = Join-Path $Dir "SHA256SUMS.txt"
if (-not (Test-Path $manifest)) { throw "manifest not found: $manifest" }

$lines = Get-Content $manifest -Encoding UTF8
Write-Output $lines[0]

$bad = 0
$good = 0
for ($i = 1; $i -lt $lines.Length; $i++) {
    $line = $lines[$i].Trim()
    if ([string]::IsNullOrEmpty($line)) { continue }

    $m = [regex]::Match($line, '^([0-9a-fA-F]{64})\s+(.+)$')
    if (-not $m.Success) { Write-Warning ("skipping unparsable line: " + $line); continue }

    $expect = $m.Groups[1].Value.ToLowerInvariant()
    $rel = $m.Groups[2].Value
    $path = Join-Path $Dir $rel

    if (-not (Test-Path $path)) {
        Write-Output ("MISSING  " + $rel)
        $bad++
        continue
    }

    $actual = (Get-FileHash -Algorithm SHA256 -Path $path).Hash.ToLowerInvariant()
    if ($actual -eq $expect) {
        $good++
    } else {
        Write-Output ("MISMATCH " + $rel)
        Write-Output ("  expect " + $expect)
        Write-Output ("  actual " + $actual)
        $bad++
    }
}

Write-Output ""
if ($bad -eq 0) {
    Write-Output ("OK: " + $good + " files match")
    exit 0
}
Write-Output ("FAIL: " + $bad + " files differ, " + $good + " ok")
exit 1
