# Build the IronCrown Android file-picker AAR.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File Tools\AndroidPlugin\build_aar.ps1
# ASCII-only script. Uses the Tuanjie AndroidPlayer OpenJDK + android-34 jar.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$ap = 'D:\unity\Editer\2022.3.62t10\Editor\Data\PlaybackEngines\AndroidPlayer'
$javac = Join-Path $ap 'OpenJDK\bin\javac.exe'
$jar = Join-Path $ap 'OpenJDK\bin\jar.exe'
$androidJar = Join-Path $ap 'SDK\platforms\android-34\android.jar'
if (-not (Test-Path -LiteralPath $javac)) { throw "javac not found: $javac" }
if (-not (Test-Path -LiteralPath $jar)) { throw "jar not found: $jar" }
if (-not (Test-Path -LiteralPath $androidJar)) { throw "android.jar not found: $androidJar" }

$src = Join-Path $PSScriptRoot 'FilePickerActivity.java'
$manifest = Join-Path $PSScriptRoot 'AndroidManifest.xml'
$outDir = Join-Path $root 'Assets\Plugins\Android'
$outAar = Join-Path $outDir 'IronCrownFilePicker.aar'
$work = Join-Path $root 'temp\android_plugin_build'
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
$classes = Join-Path $work 'classes'
New-Item -ItemType Directory -Path $classes -Force | Out-Null
New-Item -ItemType Directory -Path $outDir -Force | Out-Null

& $javac -encoding UTF-8 --release 8 -classpath $androidJar -d $classes $src 2>&1 | ForEach-Object { $_ }
if ($LASTEXITCODE -ne 0) { throw "javac failed with exit $LASTEXITCODE" }

$classJar = Join-Path $work 'classes.jar'
& $jar cf $classJar -C $classes . 2>&1 | ForEach-Object { $_ }
if ($LASTEXITCODE -ne 0) { throw "jar failed with exit $LASTEXITCODE" }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path -LiteralPath $outAar) { Remove-Item -LiteralPath $outAar -Force }
$zip = [System.IO.Compression.ZipFile]::Open($outAar, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $manifest, 'AndroidManifest.xml', [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $classJar, 'classes.jar', [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
}
finally { $zip.Dispose() }

$check = [System.IO.Compression.ZipFile]::OpenRead($outAar)
try {
    $check.Entries | ForEach-Object { "aar entry: $($_.FullName) ($($_.Length) bytes)" }
}
finally { $check.Dispose() }
$fi = Get-Item -LiteralPath $outAar
"built: $outAar ($($fi.Length) bytes)"
Remove-Item -LiteralPath $work -Recurse -Force
