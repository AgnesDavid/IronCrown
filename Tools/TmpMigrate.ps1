# TMP migration transform (ASCII-only; sources read/written as UTF-8 explicitly).
# Only statements that assign to a text component are touched; TextAnchor used by
# layout groups (childAlignment) stays as-is.
param([switch]$Apply)

$root = "D:\unity\UnityProjects\IronCrown\Assets\Scripts"
$utf8 = New-Object System.Text.UTF8Encoding($false)

$alignMap = [ordered]@{
  'TextAnchor.UpperLeft'    = 'TextAlignmentOptions.TopLeft'
  'TextAnchor.UpperCenter'  = 'TextAlignmentOptions.Top'
  'TextAnchor.UpperRight'   = 'TextAlignmentOptions.TopRight'
  'TextAnchor.MiddleLeft'   = 'TextAlignmentOptions.Left'
  'TextAnchor.MiddleCenter' = 'TextAlignmentOptions.Center'
  'TextAnchor.MiddleRight'  = 'TextAlignmentOptions.Right'
  'TextAnchor.LowerLeft'    = 'TextAlignmentOptions.BottomLeft'
  'TextAnchor.LowerCenter'  = 'TextAlignmentOptions.Bottom'
  'TextAnchor.LowerRight'   = 'TextAlignmentOptions.BottomRight'
}

$files = Get-ChildItem $root -Recurse -Filter *.cs
$total = 0

foreach ($f in $files) {
    $src = [IO.File]::ReadAllText($f.FullName, $utf8)
    $orig = $src
    $hits = 0

    # --- component type name ---
    $before = $src
    $src = $src.Replace('AddComponent<Text>', 'AddComponent<TextMeshProUGUI>')
    $src = $src.Replace('GetComponent<Text>()', 'GetComponent<TextMeshProUGUI>()')
    $src = $src.Replace('GetComponentInChildren<Text>', 'GetComponentInChildren<TextMeshProUGUI>')
    $src = $src.Replace('GetComponentsInChildren<Text>', 'GetComponentsInChildren<TextMeshProUGUI>')
    $src = $src.Replace('typeof(Text)', 'typeof(TextMeshProUGUI)')
    if ($src -ne $before) { $hits++ }

    # --- bare type name (not TextAnchor / TextMeshPro* / TextOverflowModes) ---
    $src = [regex]::Replace($src, '(?<![\w.])Text(?=[\s\[\]<>,);])(?!Anchor)', 'TextMeshProUGUI')

    # --- font asset ---
    $src = [regex]::Replace($src, '\.font\s*=\s*(_font|font)\s*;', '.font = UiFont.Asset;')

    # --- style enum ---
    $src = $src.Replace('FontStyle.Bold', 'FontStyles.Bold')
    $src = $src.Replace('FontStyle.Normal', 'FontStyles.Normal')
    $src = $src.Replace('FontStyle.Italic', 'FontStyles.Italic')

    # --- rich text ---
    $src = $src.Replace('supportRichText', 'richText')

    # --- overflow / wrap ---
    $src = $src.Replace('horizontalOverflow = HorizontalWrapMode.Overflow', 'enableWordWrapping = false; __OVF__')
    $src = $src.Replace('horizontalOverflow = HorizontalWrapMode.Wrap', 'enableWordWrapping = true')
    $src = [regex]::Replace($src, '\s*verticalOverflow = VerticalWrapMode\.Overflow', '')
    $src = $src.Replace('verticalOverflow = VerticalWrapMode.Truncate', 'overflowMode = TextOverflowModes.Truncate')
    $src = $src.Replace('__OVF__', 'overflowMode = TextOverflowModes.Overflow')

    # --- alignment: only assignments to a text component ---
    $src = [regex]::Replace($src, '(\.alignment\s*=\s*)anchor\b', '$1UiFont.Align(anchor)')
    foreach ($k in $alignMap.Keys) {
        $src = [regex]::Replace($src, '(\.alignment\s*=\s*)' + [regex]::Escape($k), '$1' + $alignMap[$k])
    }

    # --- usings ---
    if ($src -match 'TextMeshProUGUI' -and $src -notmatch 'using TMPro;') {
        $src = $src.Replace('using UnityEngine;', "using TMPro;`nusing UnityEngine;")
    }

    if ($src -ne $orig) {
        $n = 0
        $a = [regex]::Matches($orig, 'TextMeshProUGUI|FontStyles\.|TextAlignmentOptions\.|UiFont\.|richText|enableWordWrapping|overflowMode').Count
        $b = [regex]::Matches($src, 'TextMeshProUGUI|FontStyles\.|TextAlignmentOptions\.|UiFont\.|richText|enableWordWrapping|overflowMode').Count
        "{0,-20} new tokens {1,3}" -f $f.Name, ($b - $a)
        $total += ($b - $a)
        if ($Apply) { [IO.File]::WriteAllText($f.FullName, $src, $utf8) }
    }
}

"total new tokens: $total" + $(if ($Apply) { "  (APPLIED)" } else { "  (dry run)" })
