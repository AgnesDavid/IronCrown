# Fetch a 0 A.D. unit (actor + props + meshes + textures) from the GitHub mirror.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\0AD\fetch_unit.ps1 `
#       -Unit archer -Actor units/athenians/infantry_archer_b.xml -Token $env:GH_TOKEN
#
# Why: 0 A.D. units are not one file. The actor XML names a body mesh plus a list of
# <prop actor=... attachpoint=...> entries; each prop actor is another XML with its own
# mesh + texture. This script follows those references instead of guessing file names.
#
# -Token is optional. Without it the script uses raw.githubusercontent.com, which on this
# machine times out often; with a token it goes through the contents API (base64), which
# measured 2 s per file. The token is only used in memory, never written anywhere.
#
# Output: Assets\Art\0AD\Units\<Unit>\  (Meshes\*.dae, Textures\*, unit.json)
#
# Keep this file pure ASCII (Windows PowerShell 5.1 reads BOM-less files as ANSI).

param(
    [Parameter(Mandatory = $true)][string]$Unit,
    [Parameter(Mandatory = $true)][string]$Actor,
    [string]$Token = '',
    [int]$MaxProps = 8,
    [switch]$SkipTextures
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $here)
$outDir = Join-Path $root ("Assets\Art\0AD\Units\" + $Unit)
$meshDir = Join-Path $outDir 'Meshes'
$texDir = Join-Path $outDir 'Textures'
$animDir = Join-Path $outDir 'Anims'

$repoApi = 'https://api.github.com/repos/0ad/0ad/contents/binaries/data/mods/public/art'
$repoRaw = 'https://raw.githubusercontent.com/0ad/0ad/master/binaries/data/mods/public/art'
# jsdelivr maps the GitHub repo directly: no quota, measured 1 s per file. On this machine
# raw.githubusercontent always times out, so the CDN is the PRIMARY source and the contents
# API is only a fallback (60 requests/hour without a token).
$repoCdn = 'https://cdn.jsdelivr.net/gh/0ad/0ad@master/binaries/data/mods/public/art'

New-Item -ItemType Directory -Force -Path $meshDir, $texDir, $animDir | Out-Null

$headers = @{ 'User-Agent' = 'IronCrown-fetch' }
if ($Token -ne '') { $headers['Authorization'] = "token $Token" }

function Get-Bytes([string]$rel) {
    # 1) CDN
    for ($i = 1; $i -le 2; $i++) {
        try {
            $r = Invoke-WebRequest -Uri ($repoCdn + '/' + $rel) -UseBasicParsing -TimeoutSec 30
            return , $r.Content
        } catch {
            if ($i -eq 2) { break }
            Start-Sleep -Seconds 1
        }
    }
    # 2) contents API (higher quota with a token; works without one too)
    for ($i = 1; $i -le 2; $i++) {
        try {
            $r = Invoke-RestMethod -Uri ($repoApi + '/' + $rel) -Headers $headers -TimeoutSec 90
            if ($r.content) { return , [Convert]::FromBase64String(($r.content -replace '\s', '')) }
            return $null
        } catch {
            if ($i -eq 2) { break }
            Start-Sleep -Seconds (2 * $i)
        }
    }
    # 3) raw (last resort, usually times out)
    for ($i = 1; $i -le 2; $i++) {
        try {
            $r = Invoke-WebRequest -Uri ($repoRaw + '/' + $rel) -UseBasicParsing -TimeoutSec 60
            return , $r.Content
        } catch {
            if ($i -eq 2) { return $null }
            Start-Sleep -Seconds (2 * $i)
        }
    }
    return $null
}

function Get-Text([string]$rel) {
    $b = Get-Bytes $rel
    if ($b -eq $null) { return $null }
    if ($b -is [byte[]]) { return [Text.Encoding]::UTF8.GetString($b) }
    return [string]$b
}

function Save-Tex([string]$rel, [string]$dest) {
    if ((Test-Path $dest) -and ((Get-Item $dest).Length -gt 0)) { return $true }
    # 0 A.D. unit/prop textures live under art/textures/skins/ (NOT art/textures/ root).
    # Measured 2026-12-14: textures/skins/skeletal/hele/tunic_01_01.png exists.
    if (Save-Bytes ('textures/skins/' + $rel) $dest) { return $true }
    return (Save-Bytes ('textures/' + $rel) $dest)
}

function Save-Bytes([string]$rel, [string]$dest) {
    if ((Test-Path $dest) -and ((Get-Item $dest).Length -gt 0)) { return $true }
    $b = Get-Bytes $rel
    if ($b -eq $null) { Write-Host ("  MISS " + $rel); return $false }
    if ($b -is [byte[]]) { [IO.File]::WriteAllBytes($dest, $b) }
    else { [IO.File]::WriteAllText($dest, [string]$b, (New-Object Text.UTF8Encoding($false))) }
    return $true
}

# 0 A.D. actors keep the mesh and its textures in DIFFERENT groups/variants: the head
# actor has one group for the mesh and another group whose variants each carry a baseTex.
# Looking only at the mesh variant therefore returned tex = null and the prop fell back to
# a flat colour (player, 2026-12-14: "head and helmet are flat blocks"). Scan the whole
# actor for the first baseTex instead.
# NOTE: this file must stay pure ASCII -- PS 5.1 reads BOM-less files as ANSI.
function Get-FirstBaseTex([xml]$doc) {
    $tex = @($doc.SelectNodes('//texture'))
    for ($i = 0; $i -lt $tex.Count; $i++) {
        $n = $tex[$i]
        if ([string]$n.GetAttribute('name') -eq 'baseTex' -and [string]$n.GetAttribute('file') -ne '') {
            return [string]$n.GetAttribute('file')
        }
    }
    return $null
}

# --- 1. the unit actor ---------------------------------------------------------------
Write-Host ("actor: " + $Actor)
$actorText = Get-Text ('actors/' + $Actor)
if ($actorText -eq $null) { throw ('cannot fetch actor ' + $Actor) }
$actorXml = [xml]$actorText

$bodyMesh = $null
$v0 = $actorXml.actor.group.variant | Where-Object { $_.mesh } | Select-Object -First 1
if ($v0) { $bodyMesh = [string]$v0.mesh }
Write-Host ("  body mesh: " + $bodyMesh)

$bodyTex = $null
$bodyTex = Get-FirstBaseTex $actorXml
Write-Host ("  body tex : " + $bodyTex)

# --- 2. props ------------------------------------------------------------------------
# Only take the FIRST variant that carries props: a 0 A.D. actor repeats the same prop set
# across appearance variants, and taking all of them hangs 4 helmets on one head (2026-12-14).
$props = @()
$propNodes = @()
# Merge props from every variant but DEDUPE by attachpoint: helmets/shields repeat across
# appearance variants; keep only the first one per attachpoint.
$seenAttach = @{}
foreach ($p in $actorXml.SelectNodes('//prop')) {
    if ($null -eq $p) { continue }
    $a = [string]$p.GetAttribute('attachpoint')
    if ($seenAttach.ContainsKey($a)) { continue }
    $seenAttach[$a] = $true
    $propNodes += $p
}
foreach ($p in $propNodes) {
    if ($props.Count -ge $MaxProps) { break }
    $propActor = [string]$p.actor
    if ($propActor -eq '') { continue }
    $attach = [string]$p.attachpoint
    Write-Host ("  prop: " + $propActor + "  -> " + $attach)

    $entry = [ordered]@{
        name = [IO.Path]::GetFileNameWithoutExtension($propActor)
        attach = $attach
        mesh = $null
        tex = $null
    }
    $px = Get-Text ('actors/' + $propActor)
    if ($px -ne $null) {
        $pxx = [xml]$px
        $pv = $pxx.actor.group.variant | Where-Object { $_.mesh } | Select-Object -First 1
        if ($pv) {
            $entry.mesh = [string]$pv.mesh
            # the texture usually lives in ANOTHER group (see Get-FirstBaseTex), so scan the actor
            $entry.tex = Get-FirstBaseTex $pxx
        }
    } else {
        Write-Host ("    actor MISS " + $propActor)
    }
    $props += [pscustomobject]$entry
}

# --- 3. download meshes + textures ---------------------------------------------------
$meshMap = @{}
$allMeshes = @()
if ($bodyMesh) { $allMeshes += $bodyMesh }
foreach ($p in $props) { if ($p.mesh) { $allMeshes += $p.mesh } }

foreach ($m in ($allMeshes | Select-Object -Unique)) {
    $name = Split-Path $m -Leaf
    if (Save-Bytes ('meshes/' + $m) (Join-Path $meshDir $name)) {
        $meshMap[$m] = $name
        Write-Host ("  mesh ok : " + $name)
    }
}

if (-not $SkipTextures) {
    $allTex = @()
    if ($bodyTex) { $allTex += $bodyTex }
    foreach ($p in $props) { if ($p.tex) { $allTex += $p.tex } }
    foreach ($t in ($allTex | Select-Object -Unique)) {
        $name = Split-Path $t -Leaf
        Save-Tex $t (Join-Path $texDir $name) | Out-Null
    }
}

# --- 4. manifest ---------------------------------------------------------------------
$manifest = [ordered]@{
    unit = $Unit
    source = $Actor
    body = if ($bodyMesh) { $meshMap[$bodyMesh] } else { $null }
    bodyTex = if ($bodyTex) { Split-Path $bodyTex -Leaf } else { $null }
    props = @()
}
foreach ($p in $props) {
    if (-not $p.mesh -or -not $meshMap[$p.mesh]) { continue }
    $manifest.props += [ordered]@{
        name = $p.name
        attach = $p.attach
        mesh = $meshMap[$p.mesh]
        tex = if ($p.tex) { Split-Path $p.tex -Leaf } else { $null }
    }
}

$json = $manifest | ConvertTo-Json -Depth 5
$jsonPath = Join-Path $outDir 'unit.json'
[IO.File]::WriteAllText($jsonPath, $json, (New-Object Text.UTF8Encoding($false)))
Write-Host ("manifest: " + $jsonPath)
Write-Host ("meshes=" + $meshMap.Count + " props=" + $manifest.props.Count)
