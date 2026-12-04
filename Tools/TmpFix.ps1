# Fix-up pass for the TMP migration (ASCII-only).
param([switch]$Apply)

$root = "D:\unity\UnityProjects\IronCrown\Assets\Scripts"
$utf8 = New-Object System.Text.UTF8Encoding($false)

foreach ($f in (Get-ChildItem $root -Recurse -Filter *.cs)) {
    $src = [IO.File]::ReadAllText($f.FullName, $utf8)
    $orig = $src

    # 1) overflow assignment lost its receiver: "... ; overflowMode = X;" -> "... ; t.overflowMode = X;"
    $src = [regex]::Replace($src, '(enableWordWrapping = (?:true|false);\s*)overflowMode\s*=', '$1t.overflowMode =')

    # 2) leftover dangling "t.;" statements (from removing verticalOverflow)
    $src = [regex]::Replace($src, '(?m)^[ \t]*[A-Za-z_][\w.]*\.[ \t]*;[ \t]*\r?\n', '')

    if ($src -ne $orig) {
        "{0,-20} fixed" -f $f.Name
        if ($Apply) { [IO.File]::WriteAllText($f.FullName, $src, $utf8) }
    }
}
