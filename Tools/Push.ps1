# Push the IronCrown working tree to GitHub over the REST API (no git installed).
#
# Mirrors every tracked file under the repo root except build artifacts, then creates
# blobs -> tree -> commit -> moves refs/heads/main.
#
# WHY THIS FILE EXISTS (2026-12-11): the same script used to live in %TEMP% and got deleted
# after each use, so the same bug came back twice. Keep it here, ASCII-only.
#
# THE BUG IT FIXED: PowerShell 5.1's Invoke-RestMethod encodes a *string* body as ASCII, so
# any non-ASCII path in the tree payload ("docs/交接-新会话必读.md") arrived as "docs/??-?????.md"
# and GitHub happily created a second, mojibake-named file. Fix: always POST bodies as UTF-8
# bytes with '-ContentType "application/json; charset=utf-8"'. Do not "simplify" that back.
#
# NOTE: keep this file pure ASCII (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).
#
# Usage:
#   $env:GITHUB_TOKEN = "github_pat_..."
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Push.ps1 -Message "what changed"
#   ... -DryRun     # list what would change, touch nothing
#   ... -Prune      # also delete files that exist remotely but no longer exist locally
param(
    [string]$Token = $env:GITHUB_TOKEN,
    [string]$Message = "IronCrown update",
    [switch]$DryRun,
    [switch]$Prune,
    [string]$Repo = "AgnesDavid/IronCrown",
    [string]$Root = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrEmpty($Root)) { $Root = Split-Path -Parent $PSScriptRoot }
if ([string]::IsNullOrEmpty($Token)) { throw "no token: pass -Token or set GITHUB_TOKEN" }

$api = "https://api.github.com/repos/$Repo"
$headers = @{
    Authorization = "Bearer $Token"
    Accept = "application/vnd.github+json"
    "User-Agent" = "IronCrown-push"
}

# Build artifacts, caches, editor state and local backups never go to the repo.
$skipDirs = @('Library', 'Build', 'temp', 'obj', 'bin', '.vs', 'Logs', 'UserSettings',
              '.git', 'TestResults', 'backups', 'Screenshots')

function Test-Skip([string]$rel) {
    foreach ($p in ($rel -split '[\\/]')) { if ($skipDirs -contains $p) { return $true } }
    if ($rel -match '\.(log|tmp|pdb|mdb|pidb)$') { return $true }
    if ($rel -match 'csproj\.user$') { return $true }
    if ($rel -eq 'SHA256SUMS.txt') { return $true }
    return $false
}

function Get-GitBlobSha([byte[]]$bytes) {
    $sha = [Security.Cryptography.SHA1]::Create()
    $head = [Text.Encoding]::ASCII.GetBytes("blob " + $bytes.Length + "`0")
    $all = New-Object byte[] ($head.Length + $bytes.Length)
    [Array]::Copy($head, 0, $all, 0, $head.Length)
    [Array]::Copy($bytes, 0, $all, $head.Length, $bytes.Length)
    $hash = $sha.ComputeHash($all)
    $sb = New-Object Text.StringBuilder
    foreach ($b in $hash) { [void]$sb.Append($b.ToString("x2")) }
    return $sb.ToString()
}

function ConvertTo-JsonUtf8($obj, [int]$depth) {
    # NOTE the leading comma: a bare array would be unrolled into the pipeline and the
    # caller would get object[] instead of byte[], which Invoke-RestMethod rejects.
    return , ([Text.Encoding]::UTF8.GetBytes(($obj | ConvertTo-Json -Depth $depth -Compress)))
}

Write-Output "[1/5] scan local files..."
$local = @{}
Get-ChildItem -Path $Root -Recurse -File -Force | ForEach-Object {
    $rel = $_.FullName.Substring($Root.Length + 1) -replace '\\', '/'
    if (Test-Skip $rel) { return }
    $local[$rel] = $_.FullName
}
Write-Output ("      local files: " + $local.Count)

Write-Output "[2/5] fetch remote HEAD..."
$head = Invoke-RestMethod -Uri "$api/git/ref/heads/main" -Headers $headers
$headSha = $head.object.sha
$commit = Invoke-RestMethod -Uri "$api/git/commits/$headSha" -Headers $headers
$baseTree = $commit.tree.sha
Write-Output ("      HEAD " + $headSha.Substring(0, 8) + "  tree " + $baseTree.Substring(0, 8))

Write-Output "[3/5] fetch remote tree..."
$tree = Invoke-RestMethod -Uri "$api/git/trees/$baseTree`?recursive=1" -Headers $headers
$remote = @{}
foreach ($e in $tree.tree) { if ($e.type -eq 'blob') { $remote[$e.path] = $e.sha } }
Write-Output ("      remote blobs: " + $remote.Count)

Write-Output "[4/5] compare and upload changed blobs..."
$entries = New-Object System.Collections.ArrayList
$changed = 0
foreach ($rel in ($local.Keys | Sort-Object)) {
    $bytes = [IO.File]::ReadAllBytes($local[$rel])
    $sha = Get-GitBlobSha $bytes
    if ($remote.ContainsKey($rel) -and $remote[$rel] -eq $sha) { continue }

    if ($DryRun) { Write-Output ("      would upload " + $rel + "  (" + $bytes.Length + " B)"); $changed++; continue }

    $body = ConvertTo-JsonUtf8 @{ content = [Convert]::ToBase64String($bytes); encoding = "base64" } 2
    $blob = Invoke-RestMethod -Uri "$api/git/blobs" -Method Post -Headers $headers `
        -Body $body -ContentType "application/json; charset=utf-8"
    [void]$entries.Add(@{ path = $rel; mode = "100644"; type = "blob"; sha = $blob.sha })
    $changed++
    Write-Output ("      + " + $rel + "  (" + $bytes.Length + " B)")
}

# Files that exist remotely but not locally. backups/ is junk and is always pruned;
# anything else is a real deletion from the working tree, so it is only removed with -Prune.
$removed = 0
foreach ($rel in $remote.Keys) {
    if ($local.ContainsKey($rel)) { continue }
    if ($rel -notmatch '^backups/' -and -not $Prune) { Write-Output ("      ? remote-only (kept): " + $rel); continue }
    [void]$entries.Add(@{ path = $rel; mode = "100644"; type = "blob"; sha = $null })
    $removed++
    Write-Output ("      - " + $rel)
}

Write-Output ("      changed: " + $changed + "  removed: " + $removed)
if ($changed -eq 0 -and $removed -eq 0) { Write-Output "nothing to do"; exit 0 }
if ($DryRun) { Write-Output "dry run: nothing was pushed"; exit 0 }

Write-Output "[5/5] create tree / commit / update ref..."
$newTree = Invoke-RestMethod -Uri "$api/git/trees" -Method Post -Headers $headers `
    -Body (ConvertTo-JsonUtf8 @{ base_tree = $baseTree; tree = $entries } 6) `
    -ContentType "application/json; charset=utf-8"

$newCommit = Invoke-RestMethod -Uri "$api/git/commits" -Method Post -Headers $headers `
    -Body (ConvertTo-JsonUtf8 @{ message = $Message; tree = $newTree.sha; parents = @($headSha) } 4) `
    -ContentType "application/json; charset=utf-8"

$null = Invoke-RestMethod -Uri "$api/git/refs/heads/main" -Method Patch -Headers $headers `
    -Body (ConvertTo-JsonUtf8 @{ sha = $newCommit.sha } 2) `
    -ContentType "application/json; charset=utf-8"

Write-Output ("DONE: main = " + $newCommit.sha)
Write-Output ("https://github.com/" + $Repo + "/commit/" + $newCommit.sha)