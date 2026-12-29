# One-command build: Unity/Tuanjie build -> write version into the exe properties -> verify.
#
# Deliberately NOT included: code signing. Decision on 2026-12-04 was to skip it
# (a CA certificate costs money and needs a hardware token; recipients just click
# "More info -> Run anyway"). SHA256SUMS.txt covers integrity.
#
# NOTE: keep this file pure ASCII (Windows PowerShell 5.1 reads BOM-less scripts as ANSI).
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Build.ps1
#   ... -Unity "D:\path\to\Tuanjie.exe" -Project "D:\path\to\project"
param(
    [string]$Unity = "D:\unity\Editer\2022.3.62t10\Editor\Tuanjie.exe",
    [string]$Project = ""
)

$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $here
if ([string]::IsNullOrEmpty($Project)) { $Project = $root }

if (-not (Test-Path $Unity)) { throw "editor not found: $Unity" }

# Only a process using THIS project blocks the build. A copy running elsewhere
# (for example D:\finger-empire\Build\IronCrown.exe) does not lock Build\IronCrown.exe.
$projectFull = [IO.Path]::GetFullPath($Project).TrimEnd('\')
$buildPrefix = (Join-Path $projectFull 'Build') + '\'
$locked = Get-Process IronCrown -ErrorAction SilentlyContinue | Where-Object {
    $_.Path -and $_.Path.StartsWith($buildPrefix, [StringComparison]::OrdinalIgnoreCase)
}
if ($locked) {
    throw "this project's IronCrown.exe is running - close it first (the build cannot overwrite a locked exe)"
}
$editors = Get-CimInstance Win32_Process -Filter "Name = 'Tuanjie.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($projectFull, [StringComparison]::OrdinalIgnoreCase) -ge 0 }
if ($editors) {
    throw "Tuanjie is using this project - close that editor first"
}

Write-Output "[1/3] building..."
$sw = [Diagnostics.Stopwatch]::StartNew()
# -PassThru + WaitForExit: never -Wait (it waits the whole process tree and the
# licensing client keeps running, turning a 15 s build into 5 minutes).
$p = Start-Process $Unity -WindowStyle Hidden -ArgumentList '-batchmode','-nographics',
    '-projectPath',$Project,
    '-executeMethod','IronCrown.EditorTools.BuildPlayer.BuildWindowsBatch',
    # Log goes into Build\ (which is ignored by the repo and cleaned by Clean.ps1).
    # It used to be $Project\build.log, so every build left a fresh 250 KB junk file in the project root.
    '-logFile',"$Project\Build\build.log" -PassThru
$p.WaitForExit()
Write-Output ("      exit=" + $p.ExitCode + "  " + [int]$sw.Elapsed.TotalSeconds + "s")

if ($p.ExitCode -ne 0) {
    Write-Output "build FAILED, last log lines:"
    Get-Content (Join-Path $Project "Build\build.log") -Tail 20
    exit 1
}

Write-Output "[1.5/3] cleaning non-shipping build files..."
# Unity/Burst drops these next to the player. The DoNotShip suffix is Burst's own marker;
# it contains only compiler paths, and its presence in a release folder is a leak.
$transient = @(
    (Join-Path $projectFull 'Build\IronCrown_BurstDebugInformation_DoNotShip'),
    (Join-Path $projectFull 'Build\tmp')
)
foreach ($target in $transient) {
    if (Test-Path -LiteralPath $target) {
        Remove-Item -LiteralPath $target -Recurse -Force
        Write-Output ("      removed " + $target)
    }
}
# Managed debug symbols are not needed by the release player. Unity still emits
# them for Mono builds; dropping them saves about 1.9 MB of raw payload and makes
# the manifest verify only what actually ships. 0.310 still shipped them and
# the zip carried 44 PDB files (~0.9 MB compressed); 0.311 removes 45 of them.
$pdbs = Get-ChildItem -LiteralPath (Join-Path $projectFull 'Build') -Recurse -File -Filter '*.pdb' -ErrorAction SilentlyContinue
if ($pdbs) {
    $pdbBytes = ($pdbs | Measure-Object -Property Length -Sum).Sum
    foreach ($pdb in $pdbs) { Remove-Item -LiteralPath $pdb.FullName -Force }
    Write-Output ("      removed " + $pdbs.Count + " pdb files (" + [math]::Round($pdbBytes / 1MB, 2) + " MB)")
}
# The build log is useful only when the build fails; the running player writes its own log elsewhere.
$buildLog = Join-Path $projectFull 'Build\build.log'
if (Test-Path -LiteralPath $buildLog) {
    Remove-Item -LiteralPath $buildLog -Force
    Write-Output ("      removed " + $buildLog)
}

Write-Output "[2/3] writing version into exe properties..."
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here "Version.ps1")
if ($LASTEXITCODE -ne 0) { Write-Output "version step FAILED"; exit 1 }

Write-Output "[3/3] verifying hashes..."
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here "Verify.ps1")
exit $LASTEXITCODE
