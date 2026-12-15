# Fetch a 0 A.D. CAVALRY unit: horse (quadraped) + rider (biped) + reins + two anim sets.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\0AD\fetch_cavalry.ps1
#
# Why not fetch_unit.ps1: that one assumes ONE skeleton (unit actor -> body mesh + props).
# A cavalry unit is two actors with two different skeletons:
#
#   actors/units/athenians/cavalry_swordsman_b_m.xml      horse actor
#     mesh   skeletal/horse_tessalian.dae                 quadraped skeleton
#     prop   units/athenians/cavalry_swordsman_b_r.xml    -> rider actor (biped!)
#     prop   props/horse/cav_rein_leather.xml
#     anims  variants/quadraped/base_horse_*.xml          -> art/animation/quadraped/*.dae
#
#   actors/units/athenians/cavalry_swordsman_b_r.xml      rider actor
#     mesh   skeletal/new/m_tunic_short.dae               biped skeleton (same as infantry)
#     props  head / falcata / helmet
#     anims  variants/biped/rider/cavalry/base_swordsman_relax.xml
#
# Download source: cdn.jsdelivr.net serves this repo at 1 s/file with no token and no
# API quota. It rate-limits after ~50 requests/minute (HTTP 403) -> fall back to the
# contents API (base64), which still works unauthenticated at 60 requests/hour.
#
# Output: Assets\Art\0AD\Units\cavalry\ (Meshes, Textures, Anims, unit.json)
#
# Keep this file pure ASCII (Windows PowerShell 5.1 reads BOM-less files as ANSI).

param(
    [string]$Unit = 'cavalry',
    [string]$HorseActor = 'units/athenians/cavalry_swordsman_b_m.xml',
    [string]$RiderActor = 'units/athenians/cavalry_swordsman_b_r.xml',
    [string]$RiderVariant = 'biped/rider/cavalry/base_swordsman_relax.xml'
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $here)
$outDir = Join-Path $root ("Assets\Art\0AD\Units\" + $Unit)
$meshDir = Join-Path $outDir 'Meshes'
$texDir = Join-Path $outDir 'Textures'
$animDir = Join-Path $outDir 'Anims'
New-Item -ItemType Directory -Force -Path $meshDir, $texDir, $animDir | Out-Null

$art = 'binaries/data/mods/public/art'
$cdn = 'https://cdn.jsdelivr.net/gh/0ad/0ad@master/' + $art + '/'
$api = 'https://api.github.com/repos/0ad/0ad/contents/' + $art + '/'
$headers = @{ 'User-Agent' = 'IronCrown-fetch' }
$script:apiUsed = 0
$script:cdnFail = 0

# Returns raw bytes for <rel> (path under art/), or $null.
function Get-Bytes([string]$rel) {
    if ($script:cdnFail -lt 6) {
        try {
            $r = Invoke-WebRequest -Uri ($cdn + $rel) -UseBasicParsing -TimeoutSec 30
            return , $r.Content
        } catch {
            $script:cdnFail++
        }
    }
    try {
        $script:apiUsed++
        $j = Invoke-RestMethod -Uri ($api + $rel) -Headers $headers -TimeoutSec 60
        if ($j.content) { return , [Convert]::FromBase64String(($j.content -replace '\s', '')) }
    } catch {
        return $null
    }
    return $null
}

function Get-Text([string]$rel) {
    $b = Get-Bytes $rel
    if ($null -eq $b) { return $null }
    if ($b -is [byte[]]) { return [Text.Encoding]::UTF8.GetString($b) }
    return [string]$b
}

# Save one file under a target dir; <rel> is relative to art/. Existing non-empty files are kept.
function Save-Art([string]$rel, [string]$dir) {
    $name = Split-Path $rel -Leaf
    $dest = Join-Path $dir $name
    if ((Test-Path $dest) -and ((Get-Item $dest).Length -gt 0)) {
        Write-Host ("  keep  " + $name)
        return $name
    }
    $b = Get-Bytes $rel
    if ($null -eq $b) { Write-Host ("  MISS  " + $rel); return $null }
    if ($b -is [byte[]]) { [IO.File]::WriteAllBytes($dest, $b) }
    else { [IO.File]::WriteAllText($dest, [string]$b, (New-Object Text.UTF8Encoding($false))) }
    Write-Host ("  ok    " + $name + "  " + (Get-Item $dest).Length + " B")
    return $name
}

# Textures live under art/textures/skins/ (not art/textures/ root) -- 2026-12-14 measured.
function Save-Tex([string]$rel) {
    $name = Split-Path $rel -Leaf
    $dest = Join-Path $texDir $name
    if ((Test-Path $dest) -and ((Get-Item $dest).Length -gt 0)) {
        Write-Host ("  keep  " + $name)
        return $name
    }
    $b = Get-Bytes ('textures/skins/' + $rel)
    if ($null -eq $b) { $b = Get-Bytes ('textures/' + $rel) }
    if ($null -eq $b) { Write-Host ("  MISS  " + $rel); return $null }
    if ($b -is [byte[]]) { [IO.File]::WriteAllBytes($dest, $b) }
    else { [IO.File]::WriteAllText($dest, [string]$b, (New-Object Text.UTF8Encoding($false))) }
    Write-Host ("  ok    " + $name + "  " + (Get-Item $dest).Length + " B")
    return $name
}

# First <variant> that has a <mesh>, plus its baseTex.
# Some prop actors are wrapped in <qualitylevels> (e.g. props/horse/cav_rein_leather.xml);
# take the richest <actor> that actually has a <group>.
function Read-Actor([string]$rel) {
    $txt = Get-Text ('actors/' + $rel)
    if ($null -eq $txt) { Write-Host ("  actor MISS " + $rel); return $null }
    $x = [xml]$txt
    $node = $x.actor
    if ($null -eq $node -or $null -eq $node.group) {
        $cand = @($x.qualitylevels.actor) | Where-Object { $_.group } | Select-Object -Last 1
        if ($cand) { $node = $cand }
    }
    # <qualitylevels><inline version="1"><group> is where cav_rein_leather.xml keeps its real variant.
    if ($null -eq $node -or $null -eq $node.group) {
        $inl = @($x.qualitylevels.inline) | Where-Object { $_.group } | Select-Object -Last 1
        if ($inl) { $node = $inl }
    }
    if ($null -eq $node) { Write-Host ("  actor has no group: " + $rel); return $null }
    $v = $node.group.variant | Where-Object { $_.mesh } | Select-Object -First 1
    if (-not $v) { Write-Host ("  actor has no mesh: " + $rel); return $null }
    $o = [ordered]@{ actor = $rel; mesh = [string]$v.mesh; tex = $null; props = @() }
    if ($v.textures) {
        $t = @($v.textures.texture) | Where-Object { $_.name -eq 'baseTex' } | Select-Object -First 1
        if ($t) { $o.tex = [string]$t.file }
    }
    foreach ($p in @($v.props.prop)) {
        if ($p -and $p.actor) {
            $o.props += , ([ordered]@{ actor = [string]$p.actor; attach = [string]$p.attachpoint })
        }
    }
    return $o
}

function Read-Anims([string]$variantRel) {
    $txt = Get-Text ('variants/' + $variantRel)
    if ($null -eq $txt) { Write-Host ("  variant MISS " + $variantRel); return @() }
    $x = [xml]$txt
    $list = @()
    foreach ($a in @($x.variant.animations.animation)) {
        if ($a -and $a.file) { $list += , ([string]$a.file + '|' + [string]$a.name) }
    }
    return $list
}

# --- 1. horse -------------------------------------------------------------------------
Write-Host '== horse actor'
$horse = Read-Actor $HorseActor
if ($null -eq $horse) { throw 'horse actor unreadable' }
Write-Host ('  mesh=' + $horse.mesh + '  tex=' + $horse.tex + '  props=' + $horse.props.Count)
$horseMesh = Save-Art ('meshes/' + $horse.mesh) $meshDir

# horse coat + mane/tail come from the *variant*, not the actor: variants/quadraped/horse/brown.xml
$horseVariant = Get-Text 'variants/quadraped/horse/brown.xml'
$horseTex = $null
$hairProps = @()
if ($horseVariant) {
    $bx = [xml]$horseVariant
    $bt = @($bx.variant.textures.texture) | Where-Object { $_.name -eq 'baseTex' } | Select-Object -First 1
    if ($bt) { $horseTex = Save-Tex ([string]$bt.file) }
    foreach ($p in @($bx.variant.props.prop)) { if ($p.actor) { $hairProps += , [string]$p.actor } }
} else {
    Write-Host '  variant MISS quadraped/horse/brown.xml'
}

# --- 2. rider -------------------------------------------------------------------------
Write-Host '== rider actor'
$rider = Read-Actor $RiderActor
if ($null -eq $rider) { throw 'rider actor unreadable' }
Write-Host ('  mesh=' + $rider.mesh + '  tex=' + $rider.tex + '  props=' + $rider.props.Count)
$riderMesh = Save-Art ('meshes/' + $rider.mesh) $meshDir
# rider body texture: the actor lists 3 tunic colours in a second <group>; take the first.
$riderTex = $null
try {
    $rx = [xml](Get-Text ('actors/' + $RiderActor))
    $tg = @($rx.actor.group) | Where-Object { $_.variant.textures } | Select-Object -First 1
    if ($tg) {
        $t = @($tg.variant | ForEach-Object { @($_.textures.texture) } |
               Where-Object { $_.name -eq 'baseTex' } | Select-Object -First 1)
        if ($t) { $riderTex = Save-Tex ([string]$t[0].file) }
    }
} catch { }
if (-not $riderTex -and $rider.tex) { $riderTex = Save-Tex $rider.tex }

$riderProps = @()
foreach ($pr in $rider.props) {
    $pa = $pr.actor
    Write-Host ('  prop actor: ' + $pa + ' -> ' + $pr.attach)
    $pa = $pa
    $o = Read-Actor $pa
    if ($null -eq $o) { continue }
    $m = Save-Art ('meshes/' + $o.mesh) $meshDir
    if (-not $m) { continue }
    $t = $null
    if ($o.tex) { $t = Save-Tex $o.tex }
    $riderProps += , [ordered]@{
        name = [IO.Path]::GetFileNameWithoutExtension($pa)
        actor = $pa
        attach = $pr.attach
        mesh = $m
        tex = $t
    }
}

# --- 3. reins + horse hair ------------------------------------------------------------
Write-Host '== tack'
$tack = @()
$tackActors = @()
foreach ($h in $horse.props) {
    if ($h.actor -notmatch 'cav_rein') { continue }
    $tackActors += , ([ordered]@{ actor = $h.actor; attach = $h.attach })
}
foreach ($h in $hairProps) { $tackActors += , ([ordered]@{ actor = $h; attach = 'hair' }) }
foreach ($ta in $tackActors) {
    $pa = $ta.actor
    Write-Host ('  tack actor: ' + $pa + ' -> ' + $ta.attach)
    $o = Read-Actor $pa
    if ($null -eq $o) { continue }
    $m = Save-Art ('meshes/' + $o.mesh) $meshDir
    if (-not $m) { continue }
    $t = $null
    if ($o.tex) { $t = Save-Tex $o.tex }
    $tack += , [ordered]@{
        name = [IO.Path]::GetFileNameWithoutExtension($pa)
        actor = $pa
        attach = $ta.attach
        mesh = $m
        tex = $t
    }
}

# --- 4. animations --------------------------------------------------------------------
# Whitelist, not "everything the variant lists": base_horse_run.xml alone pulls in 22 clips
# (~30 MB) and we only animate Idle / Walk / Run / Attack. Same for the rider.
Write-Host '== horse animations'
$horseAnims = @()
$horseWant = @(
    'animation/quadraped/horse_idle_01.dae|Idle',
    'animation/quadraped/horse_walk.dae|Walk',
    'animation/quadraped/horse_gallop.dae|Run',
    'animation/quadraped/horse_attack_01.dae|Attack'
)
foreach ($pair in $horseWant) {
    $rel = ($pair -split '\|')[0]
    $nm = ($pair -split '\|')[1]
    $f = Save-Art $rel $animDir
    if ($f) { $horseAnims += , ($f + '|' + $nm) }
}

Write-Host '== rider animations'
$riderAnims = @()
$riderWant = @(
    'animation/biped/rider/cavalry/generic/idle_relax_01.dae|Idle',
    'animation/biped/rider/cavalry/generic/trot_relax.dae|Walk',
    'animation/biped/rider/cavalry/generic/gallop_ready.dae|Run',
    'animation/biped/rider/cavalry/generic/attack_melee_01.dae|Attack'
)
foreach ($pair in $riderWant) {
    $rel = ($pair -split '\|')[0]
    $nm = ($pair -split '\|')[1]
    $f = Save-Art $rel $animDir
    if ($f) { $riderAnims += , ($f + '|' + $nm) }
}

# --- 5. manifest ----------------------------------------------------------------------
$manifest = [ordered]@{
    unit = $Unit
    kind = 'cavalry'
    horse = [ordered]@{ body = $horseMesh; bodyTex = $horseTex; source = $HorseActor }
    rider = [ordered]@{ body = $riderMesh; bodyTex = $riderTex; source = $RiderActor; props = $riderProps }
    tack = $tack
    horseAnims = $horseAnims
    riderAnims = $riderAnims
}
$json = $manifest | ConvertTo-Json -Depth 6
[IO.File]::WriteAllText((Join-Path $outDir 'unit.json'), $json, (New-Object Text.UTF8Encoding($false)))
Write-Host ('manifest written  riderProps=' + $riderProps.Count + ' tack=' + $tack.Count +
            ' horseAnims=' + $horseAnims.Count + ' riderAnims=' + $riderAnims.Count +
            ' apiCalls=' + $script:apiUsed)
