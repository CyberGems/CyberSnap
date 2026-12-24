# Fails when a XAML or C# surface paints a literal hex color, calls a color factory
# with literal channels, passes a literal named color string (Color.FromName("White"),
# ColorConverter.ConvertFromString("White"), ColorTranslator.FromHtml("White")), or names
# a built-in color or brush (Color.White, Colors.Black, Brushes.Red, ...) in C# or a
# built-in color name (Background="White", Color="Black", ...) in XAML instead of
# reading a token from the theme. The palette lives in
# src/CyberSnap/UI/Theme.cs, src/CyberSnap/UI/Tints.cs and src/CyberSnap/UI/BrandPalettes.cs;
# every other literal is a color that cannot answer a theme switch, which is how
# Light/Grayscale drift gets in.
#
# Existing debt is tracked in scripts/ThemeColorBaseline.json: a file may keep the
# exact literals recorded there, but any new literal (or an extra use of one) fails.
# Literal C# Color.FromArgb/FromRgb calls use the same keys as hex literals: six
# digits (RRGGBB) when alpha is omitted, eight (AARRGGBB) otherwise. Named colors that
# paint nothing (Transparent, Empty) are allowed; every visible named color, including
# content backgrounds, must use a Theme token.
# Migrate a color to a token, then refresh the baseline to lock the improvement in:
#
#   pwsh -File scripts/Test-HardcodedThemeColors.ps1 -UpdateBaseline
#
# Usage: pwsh -File scripts/Test-HardcodedThemeColors.ps1 [-UpdateBaseline]
[CmdletBinding()]
param(
    [string]$SourceRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/CyberSnap'),
    [string]$BaselinePath = (Join-Path $PSScriptRoot 'ThemeColorBaseline.json'),
    [switch]$UpdateBaseline
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

if (-not (Test-Path -LiteralPath $SourceRoot)) {
    throw "Source root not found: $SourceRoot"
}

# The palette itself is where literals are allowed to live.
$paletteFiles = @(
    'src/CyberSnap/UI/Theme.cs',
    'src/CyberSnap/UI/Tints.cs',
    'src/CyberSnap/UI/BrandPalettes.cs'
)

$colorPattern = '(?<![0-9A-Za-z])#(?<hex>[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?)(?![0-9A-Za-z])'
$colorCallPattern = '(?<![0-9A-Za-z_])(?:[A-Za-z_][A-Za-z0-9_]*\.)+From(?<kind>Argb|Rgb)\s*\((?<args>[^()]*)\)'

# Names from System.Drawing.KnownColor plus the WPF Colors/Brushes palette.
$namedColorNames = @(
    'ActiveBorder', 'ActiveCaption', 'ActiveCaptionText', 'AliceBlue', 'AntiqueWhite', 'AppWorkspace', 'Aqua', 'Aquamarine',
    'Azure', 'Beige', 'Bisque', 'Black', 'BlanchedAlmond', 'Blue', 'BlueViolet', 'Brown',
    'BurlyWood', 'ButtonFace', 'ButtonHighlight', 'ButtonShadow', 'CadetBlue', 'Chartreuse', 'Chocolate', 'Control',
    'ControlDark', 'ControlDarkDark', 'ControlLight', 'ControlLightLight', 'ControlText', 'Coral', 'CornflowerBlue', 'Cornsilk',
    'Crimson', 'Cyan', 'DarkBlue', 'DarkCyan', 'DarkGoldenrod', 'DarkGray', 'DarkGreen', 'DarkKhaki',
    'DarkMagenta', 'DarkOliveGreen', 'DarkOrange', 'DarkOrchid', 'DarkRed', 'DarkSalmon', 'DarkSeaGreen', 'DarkSlateBlue',
    'DarkSlateGray', 'DarkTurquoise', 'DarkViolet', 'DeepPink', 'DeepSkyBlue', 'Desktop', 'DimGray', 'DodgerBlue',
    'Firebrick', 'FloralWhite', 'ForestGreen', 'Fuchsia', 'Gainsboro', 'GhostWhite', 'Gold', 'Goldenrod',
    'GradientActiveCaption', 'GradientInactiveCaption', 'Gray', 'GrayText', 'Green', 'GreenYellow', 'Highlight', 'HighlightText',
    'Honeydew', 'HotPink', 'HotTrack', 'InactiveBorder', 'InactiveCaption', 'InactiveCaptionText', 'IndianRed', 'Indigo',
    'Info', 'InfoText', 'Ivory', 'Khaki', 'Lavender', 'LavenderBlush', 'LawnGreen', 'LemonChiffon',
    'LightBlue', 'LightCoral', 'LightCyan', 'LightGoldenrodYellow', 'LightGray', 'LightGreen', 'LightPink', 'LightSalmon',
    'LightSeaGreen', 'LightSkyBlue', 'LightSlateGray', 'LightSteelBlue', 'LightYellow', 'Lime', 'LimeGreen', 'Linen',
    'Magenta', 'Maroon', 'MediumAquamarine', 'MediumBlue', 'MediumOrchid', 'MediumPurple', 'MediumSeaGreen', 'MediumSlateBlue',
    'MediumSpringGreen', 'MediumTurquoise', 'MediumVioletRed', 'Menu', 'MenuBar', 'MenuHighlight', 'MenuText', 'MidnightBlue',
    'MintCream', 'MistyRose', 'Moccasin', 'NavajoWhite', 'Navy', 'OldLace', 'Olive', 'OliveDrab',
    'Orange', 'OrangeRed', 'Orchid', 'PaleGoldenrod', 'PaleGreen', 'PaleTurquoise', 'PaleVioletRed', 'PapayaWhip',
    'PeachPuff', 'Peru', 'Pink', 'Plum', 'PowderBlue', 'Purple', 'Red', 'RosyBrown',
    'RoyalBlue', 'SaddleBrown', 'Salmon', 'SandyBrown', 'ScrollBar', 'SeaGreen', 'SeaShell', 'Sienna',
    'Silver', 'SkyBlue', 'SlateBlue', 'SlateGray', 'Snow', 'SpringGreen', 'SteelBlue', 'Tan',
    'Teal', 'Thistle', 'Tomato', 'Transparent', 'Turquoise', 'Violet', 'Wheat', 'White',
    'WhiteSmoke', 'Window', 'WindowFrame', 'WindowText', 'Yellow', 'YellowGreen'
)

# Named members that paint nothing and are legitimate anywhere.
$allowedNamedColors = @('Transparent', 'Empty')

# Matches Color.White, Colors.Black, Brushes.Red and common aliases such as
# WpfBrushes.White, MediaBrushes.Gray, DrawingColor.White or WpfColor.Black.
$namedColorPattern = '(?<![0-9A-Za-z_])(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?:Color|Colors|Brushes|[A-Za-z_][A-Za-z0-9_]*?(?:Color|Colors|Brushes))\.(?<name>[A-Z][A-Za-z0-9]*)\b'

# Calls that convert a color string, including aliases and converter instances.
# Every string literal inside the arguments is checked as a possible named color.
$colorStringCallPatterns = @(
    '(?<![0-9A-Za-z_])(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?:[A-Za-z_][A-Za-z0-9_]*)?Color\.FromName\s*\((?<args>[^()]*)\)',
    '(?<![0-9A-Za-z_])(?:new\s+)?(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?:[A-Za-z_][A-Za-z0-9_]*)?(?:Color|Brush)Converter\s*(?:\(\s*\))?\s*\.\s*ConvertFromString\s*\((?<args>[^()]*)\)',
    '(?<![0-9A-Za-z_])(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?:[A-Za-z_][A-Za-z0-9_]*)?ColorTranslator\.FromHtml\s*\((?<args>[^()]*)\)'
)

$namedColorLookup = @{}
foreach ($name in $namedColorNames) {
    $namedColorLookup[$name.ToLowerInvariant()] = $name
}

# XAML attributes that expect a Brush or Color; attached forms such as
# TextElement.Foreground are matched by their local name.
$xamlColorAttributes = @(
    'Background', 'BorderBrush', 'CaretBrush', 'Color', 'Fill', 'Foreground',
    'OpacityMask', 'SelectionBrush', 'SelectionTextBrush', 'Stroke'
)
$xamlColorAttributePattern = '(?<![0-9A-Za-z_.:-])(?:[A-Za-z_][A-Za-z0-9_]*:)?(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?<name>Background|BorderBrush|CaretBrush|Color|Fill|Foreground|OpacityMask|SelectionBrush|SelectionTextBrush|Stroke)\s*=\s*"(?<value>[^"]*)"'
$setterTagPattern = '<Setter\b[^>]*>'
$setterPropertyPattern = '\bProperty\s*=\s*"(?<property>[^"]+)"'
$setterValuePattern = '\bValue\s*=\s*"(?<value>[^"]*)"'

function Get-RelativePath([string]$path) {
    return [System.IO.Path]::GetRelativePath($repoRoot, $path).Replace('\', '/')
}

function Add-ColorCount([hashtable]$counts, [string]$key) {
    if ($counts.ContainsKey($key)) {
        $counts[$key] = [int]$counts[$key] + 1
    }
    else {
        $counts[$key] = 1
    }
}

function Add-NamedColorLiteral([hashtable]$counts, [string]$value) {
    $key = $namedColorLookup[$value.Trim().ToLowerInvariant()]
    if ($null -eq $key) { return }
    if ($allowedNamedColors -ccontains $key) { return }
    Add-ColorCount $counts $key
}

function Convert-ColorChannel([string]$literal) {
    $value = 0
    if ($literal -match '^0[xX][0-9A-Fa-f]+$') {
        try { $value = [Convert]::ToInt32($literal.Substring(2), 16) }
        catch { return -1 }
    }
    elseif ($literal -match '^\d+$') {
        if (-not [int]::TryParse($literal, [ref]$value)) { return -1 }
    }
    else {
        return -1
    }
    if ($value -lt 0 -or $value -gt 255) { return -1 }
    return $value
}

function Get-ColorCounts([string]$text, [string]$extension) {
    # Comments describe colors without painting them; a literal in prose is not debt.
    if ($extension -eq '.xaml') {
        $text = [regex]::Replace($text, '<!--.*?-->', '', 'Singleline')
    }
    else {
        $text = [regex]::Replace($text, '/\*.*?\*/', '', 'Singleline')
        $text = [regex]::Replace($text, '(^|\s)//[^\r\n]*', '$1', 'Multiline')
    }

    $counts = @{}
    foreach ($match in [regex]::Matches($text, $colorPattern)) {
        Add-ColorCount $counts $match.Groups['hex'].Value.ToUpperInvariant()
    }

    if ($extension -eq '.cs') {
        foreach ($match in [regex]::Matches($text, $colorCallPattern)) {
            $kind = $match.Groups['kind'].Value
            $parts = @($match.Groups['args'].Value -split ',' | ForEach-Object { $_.Trim() })
            if ($kind -eq 'Rgb' -and $parts.Count -ne 3) { continue }
            if ($kind -eq 'Argb' -and $parts.Count -ne 3 -and $parts.Count -ne 4) { continue }

            $channels = @()
            $valid = $true
            foreach ($part in $parts) {
                $channel = Convert-ColorChannel $part
                if ($channel -lt 0) {
                    $valid = $false
                    break
                }
                $channels += $channel
            }
            if (-not $valid) { continue }

            if ($channels.Count -eq 4) {
                $key = '{0:X2}{1:X2}{2:X2}{3:X2}' -f $channels[0], $channels[1], $channels[2], $channels[3]
            }
            else {
                $key = '{0:X2}{1:X2}{2:X2}' -f $channels[0], $channels[1], $channels[2]
            }
            Add-ColorCount $counts $key
        }

        foreach ($match in [regex]::Matches($text, $namedColorPattern)) {
            $name = $match.Groups['name'].Value
            if ($allowedNamedColors -ccontains $name) { continue }
            if ($namedColorNames -cnotcontains $name) { continue }
            Add-ColorCount $counts $match.Value
        }

        foreach ($pattern in $colorStringCallPatterns) {
            foreach ($match in [regex]::Matches($text, $pattern)) {
                foreach ($literal in [regex]::Matches($match.Groups['args'].Value, '"(?<value>[^"]*)"')) {
                    Add-NamedColorLiteral $counts $literal.Groups['value'].Value
                }
            }
        }
    }
    elseif ($extension -eq '.xaml') {
        foreach ($match in [regex]::Matches($text, $xamlColorAttributePattern)) {
            Add-NamedColorLiteral $counts $match.Groups['value'].Value
        }

        foreach ($tag in [regex]::Matches($text, $setterTagPattern)) {
            $property = [regex]::Match($tag.Value, $setterPropertyPattern)
            if (-not $property.Success) { continue }
            $localName = ($property.Groups['property'].Value -split '[.:]')[-1]
            if ($xamlColorAttributes -notcontains $localName) { continue }
            $valueMatch = [regex]::Match($tag.Value, $setterValuePattern)
            if (-not $valueMatch.Success) { continue }
            Add-NamedColorLiteral $counts $valueMatch.Groups['value'].Value
        }
    }
    return $counts
}

$files = Get-ChildItem -LiteralPath $SourceRoot -Recurse -File -Include '*.xaml', '*.cs' |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } |
    Where-Object { $paletteFiles -notcontains (Get-RelativePath $_.FullName) } |
    Sort-Object FullName

$actual = [ordered]@{}
foreach ($file in $files) {
    $relative = Get-RelativePath $file.FullName
    $counts = Get-ColorCounts (Get-Content -LiteralPath $file.FullName -Raw) $file.Extension
    if ($counts.Count -eq 0) { continue }

    $entry = [ordered]@{}
    foreach ($hex in ($counts.Keys | Sort-Object)) { $entry[$hex] = $counts[$hex] }
    $actual[$relative] = $entry
}

if ($UpdateBaseline) {
    $json = $actual | ConvertTo-Json -Depth 5
    Set-Content -LiteralPath $BaselinePath -Value $json -Encoding utf8
    Write-Host "Test-HardcodedThemeColors: baseline updated ($($actual.Count) file(s)) -> $BaselinePath"
    exit 0
}

if (-not (Test-Path -LiteralPath $BaselinePath)) {
    throw "Baseline not found: $BaselinePath. Run with -UpdateBaseline once to record the current debt."
}
$baseline = Get-Content -LiteralPath $BaselinePath -Raw | ConvertFrom-Json -AsHashtable

$problems = New-Object System.Collections.Generic.List[string]
$stale = New-Object System.Collections.Generic.List[string]
$checked = 0

foreach ($relative in $actual.Keys) {
    $allowed = $baseline[$relative]
    if ($null -eq $allowed) { $allowed = @{} }

    foreach ($hex in $actual[$relative].Keys) {
        $count = $actual[$relative][$hex]
        $checked += $count
        $limit = if ($allowed.ContainsKey($hex)) { [int]$allowed[$hex] } else { 0 }
        if ($count -gt $limit) {
            $problems.Add("$relative  $hex x$count  (baseline x$limit)")
        }
    }
}

foreach ($relative in $baseline.Keys) {
    foreach ($hex in $baseline[$relative].Keys) {
        $limit = [int]$baseline[$relative][$hex]
        $count = if ($actual.Contains($relative) -and $actual[$relative].Contains($hex)) { [int]$actual[$relative][$hex] } else { 0 }
        if ($count -lt $limit) {
            $stale.Add("$relative  $hex x$count  (baseline x$limit)")
        }
    }
}

Write-Host "Test-HardcodedThemeColors: $checked literal(s) checked across $($actual.Count) file(s)"

if ($stale.Count -gt 0) {
    Write-Host ''
    Write-Host "Baseline is looser than the code ($($stale.Count)); run -UpdateBaseline to tighten it:" -ForegroundColor Yellow
    foreach ($item in $stale) { Write-Host "  $item" -ForegroundColor Yellow }
}

if ($problems.Count -gt 0) {
    Write-Host ''
    Write-Host "Hardcoded theme colors found ($($problems.Count)):" -ForegroundColor Red
    foreach ($problem in $problems) { Write-Host "  $problem" -ForegroundColor Red }
    throw 'Replace the colors above with a Theme token, or record the debt with -UpdateBaseline and justify it.'
}

Write-Host 'Test-HardcodedThemeColors: OK'
