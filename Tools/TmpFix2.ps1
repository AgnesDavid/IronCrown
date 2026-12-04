# TMP migration fix-up 2: helper parameter types and font assignments.
param([switch]$Apply)

$root = "D:\unity\UnityProjects\IronCrown\Assets\Scripts"
$utf8 = New-Object System.Text.UTF8Encoding($false)

foreach ($f in (Get-ChildItem $root -Recurse -Filter *.cs)) {
    $src = [IO.File]::ReadAllText($f.FullName, $utf8)
    $orig = $src

    # parameter/field declarations: "FontStyle style" -> "FontStyles style"
    $src = [regex]::Replace($src, 'FontStyle\s+(?=[A-Za-z_])', 'FontStyles ')

    # ".font = font" / ".font = font != null ? font : _font;" -> UiFont.Asset
    $src = [regex]::Replace($src, '\.font\s*=\s*font\b[^;\r\n]*;', '.font = UiFont.Asset;')

    if ($src -ne $orig) {
        "{0,-20} fixed" -f $f.Name
        if ($Apply) { [IO.File]::WriteAllText($f.FullName, $src, $utf8) }
    }
}
