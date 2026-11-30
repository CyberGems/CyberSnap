# Fails when visible XAML text has no catalog key.
#
# LocalizationService.ApplyTo translates a XAML literal only when that exact
# text exists as a key in the active locale. A literal with no key therefore
# renders English in every language while Test-Localization.ps1 still reports
# 100 percent coverage, because that guard only checks keys referenced from
# code and does not inventory XAML text. Settings sections, JPG quality levels,
# recording options and the gallery tooltips all shipped this way.
#
# Usage: pwsh -File scripts/Test-MissingXamlText.ps1
[CmdletBinding()]
param(
    [string]$UiDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/CyberSnap/UI'),
    [string]$LocalesDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/CyberSnap/Localization')
)

$ErrorActionPreference = 'Stop'

$englishPath = Join-Path $LocalesDirectory 'en.json'
foreach ($path in @($UiDirectory, $englishPath)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Not found: $path" }
}

# JsonDocument, not ConvertFrom-Json: this catalog holds keys that differ only
# in case ("Color Picker"/"Color picker") and PowerShell's parser rejects it.
$document = [System.Text.Json.JsonDocument]::Parse((Get-Content -LiteralPath $englishPath -Raw))
try {
    $keys = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($property in $document.RootElement.EnumerateObject()) {
        [void]$keys.Add($property.Name)
    }
}
finally {
    $document.Dispose()
}

# Visible text properties. Binding syntax ({Binding ...}) and element syntax
# (<Button.Content>) are skipped: neither holds a literal in the attribute.
$attributes = @('Text', 'Content', 'Header', 'Watermark', 'ToolTip', 'Title')

# Literals that legitimately carry no translation, each with the reason. Keep
# this list explicit: a broad pattern would hide the defects this guard exists
# to catch.
$exempt = @{
    # Code-behind assigns the real, translated text before the value is shown:
    # the trimmer banner starts Collapsed with Opacity 0 and ShowBanner always
    # writes the text first; the toast Save tooltip is rewritten by
    # RefreshOverlayButtonAccessibility. The literals below are design-time
    # placeholders that never reach the screen.
    'Action'      = 'VideoTrimmerWindow banner placeholder, replaced by ShowBanner before display.'
    'Save preview' = 'ToastWindow tooltip placeholder, replaced by RefreshOverlayButtonAccessibility.'
    # Fixed branding and version-independent product text.
    '© 2026 CyberGems'        = 'Copyright line, identical in every language.'
    '© CyberGems • 2026'      = 'Copyright line, identical in every language.'
    'Cyber'                   = 'About window wordmark half.'
    'Snap'                    = 'About window wordmark half.'
    'CyberSnap widget'        = 'Product name.'
    # Wizard close button: a drawn X, the same glyph in every language.
    'X'                       = 'Setup wizard close glyph.'
}

function ConvertFrom-XamlText([string]$value) {
    # MatchEvaluator script blocks take the match as their first positional
    # parameter; the automatic $args is not populated in this context.
    $decoded = [Text.RegularExpressions.Regex]::Replace($value, '&#x([0-9A-Fa-f]+);', {
            param($match)
            [string][char][Convert]::ToInt32($match.Groups[1].Value, 16)
        })
    $decoded = [Text.RegularExpressions.Regex]::Replace($decoded, '&#(\d+);', {
            param($match)
            [string][char][int]$match.Groups[1].Value
        })
    $decoded = $decoded -replace '&lt;', '<' -replace '&gt;', '>' -replace '&quot;', '"' -replace '&apos;', "'"
    $decoded = $decoded -replace '&amp;', '&'
    return $decoded
}

# A lone non-alphanumeric character is an icon glyph or a separator, never
# translatable text: Segoe MDL2 assets, ticks, arrows, bullet separators (#, ·).
# A Chinese, Japanese or Korean character is a single glyph too (the wizard's
# close button is Content="X"). A lone Latin letter still counts as text.
function Test-IsIconGlyph([string]$value) {
    if ($value.Length -ne 1) { return $false }
    if ($value -cmatch '^[\u4E00-\u9FFF\u3400-\u4DBF]$') { return $true }
    return -not [char]::IsLetterOrDigit($value, 0)
}

# Numbers, units, dimensions and separator runs need no translation.
function Test-IsNumeric([string]$value) {
    return $value -match '^[\d\s.,%×:+\-/()≠≤≥<>]+$' -or
           $value -match '^\d+\s?(p|ms|px|fps|s|kb|mb)$'
}

# True when the element sits inside a block marked Visibility="Collapsed".
# A retired settings block keeps its literal text in XAML but never renders, so
# flagging it would be noise. The walk is depth-based: at the point of interest,
# every element still open is the one whose open and close tags straddle it.
function Test-InsideRetiredBlock([string]$text, [int]$index) {
    $before = $text.Substring(0, $index)

    # Self-closing tags render nothing, so they are removed before counting.
    $opens = [Text.RegularExpressions.Regex]::Matches($before, '<([A-Za-z_][\w.]*)(?![^>]*/>)[^>]*>')
    $retired = $false

    foreach ($open in $opens) {
        $name = $open.Groups[1].Value

        # Depth: how many same-name elements are still open at this point.
        $sameOpens = 0
        foreach ($other in $opens) {
            if ($other.Groups[1].Value -eq $name -and $other.Index -le $open.Index) { $sameOpens++ }
        }
        $sameCloses = ([Text.RegularExpressions.Regex]::Matches($before, '</' + [Text.RegularExpressions.Regex]::Escape($name) + '>')).Count
        if ($sameCloses -ge $sameOpens) { continue }   # this element already closed

        if ($open.Groups[0].Value -match 'Visibility\s*=\s*"Collapsed"') { $retired = $true; break }
    }

    return $retired
}

$problems = New-Object System.Collections.Generic.List[string]
$checked = 0
$translated = 0
$skipped = 0
$exempted = New-Object System.Collections.Generic.List[string]

$files = Get-ChildItem -LiteralPath $UiDirectory -Recurse -File -Filter '*.xaml'

foreach ($file in $files) {
    $text = [IO.File]::ReadAllText($file.FullName)
    $relative = $file.FullName.Substring((Split-Path -Parent $PSScriptRoot).Length + 1).Replace('\', '/')

    # Comments are stripped first so commented-out markup never counts.
    $withoutComments = [Text.RegularExpressions.Regex]::Replace($text, '<!--[\s\S]*?-->', '')

    foreach ($attribute in $attributes) {
        # The lookbehind allows ">" so sibling attributes on one line are found:
        # <Run Text="Cyber"/><Run Text="Snap"/> puts a ">" before the second Text.
        $pattern = '(?<![\w:.-])' + $attribute + '\s*=\s*"(?!\{)([^"]*)"'
        foreach ($match in [Text.RegularExpressions.Regex]::Matches($withoutComments, $pattern)) {
            $raw = $match.Groups[1].Value
            if ([string]::IsNullOrWhiteSpace($raw)) { continue }

            # The enclosing start tag: a Source* attached property wins over the
            # literal, so ApplyTo already translates this element. The "<" is
            # searched after any previous ">" so siblings on one line stay apart.
            $open = $withoutComments.LastIndexOf('<', $match.Index)
            $close = $withoutComments.IndexOf('>', $match.Index)
            if ($open -lt 0 -or $close -le $open) { continue }
            # No ">" may sit between the opening "<" and this attribute, otherwise
            # the attribute belongs to a sibling element that already closed.
            if ($withoutComments.IndexOf('>', $open) -lt $match.Index) {
                $open = $withoutComments.LastIndexOf('<', $match.Index)
            }
            $tag = $withoutComments.Substring($open, $close - $open + 1)
            # A Source* property only covers its own attribute: SourceToolTip
            # translates the ToolTip and says nothing about Content. Treating any
            # Source* as covering the whole element hid ResetHotkeysBtn's
            # Content="Reset all", which really was English in five locales.
            $sourceName = switch ($attribute) {
                'Text' { 'SourceText' }
                'Content' { 'SourceContent' }
                'Header' { 'SourceHeader' }
                'ToolTip' { 'SourceToolTip' }
                default { $null }
            }
            if ($sourceName) {
                $sourceMatch = [Text.RegularExpressions.Regex]::Match($tag,
                    'LocalizationService\.' + $sourceName + '\s*=\s*"([^"]*)"')
                if ($sourceMatch.Success) {
                    # The attached property wins over the literal, so the element is
                    # translated through that text. It still must be a real key, or
                    # the element renders its own English fallback.
                    $sourceText = ConvertFrom-XamlText $sourceMatch.Groups[1].Value
                    if ($keys.Contains($sourceText)) { $translated++; continue }
                    $checked++
                    $line = $withoutComments.Substring(0, $match.Index).Split("`n").Count
                    $problems.Add("$relative`:$line  $sourceName=`"$sourceText`" (attached property is not a catalog key)")
                    continue
                }
            }

            $value = ConvertFrom-XamlText $raw
            if ($keys.Contains($value)) { $translated++; continue }
            if (Test-IsIconGlyph $value) { $skipped++; continue }
            if (Test-IsNumeric $value.Trim()) { $skipped++; continue }
            if ($value.Trim() -match '^[A-Z0-9]{2,8}$') { $skipped++; continue }   # Acronyms: PNG, RGB, OCR, QR
            if ($value.Trim() -match '^https?://') { $skipped++; continue }

            $trimmed = $value.Trim()
            if ($exempt.ContainsKey($trimmed)) {
                $exempted.Add("$($file.BaseName): $trimmed")
                continue
            }
            if (Test-InsideRetiredBlock -text $withoutComments -index $match.Index) { $skipped++; continue }

            $checked++
            $line = $withoutComments.Substring(0, $match.Index).Split("`n").Count
            $problems.Add("$relative`:$line  $attribute=`"$trimmed`"")
        }
    }
}

Write-Host "Test-MissingXamlText: $($files.Count) XAML file(s) scanned"
Write-Host "  $translated literal(s) already covered by the English catalog"
Write-Host "  $skipped icon glyph, number, acronym or URL"
Write-Host "  $($exempted.Count) documented exemption(s)"
Write-Host "  $checked literal(s) needing a catalog key"

if ($problems.Count -gt 0) {
    Write-Host ''
    Write-Host "Visible text with no English catalog key ($($problems.Count))." -ForegroundColor Red
    Write-Host 'ApplyTo cannot translate these, so they render in English in every language.' -ForegroundColor Red
    foreach ($problem in $problems) { Write-Host "  $problem" -ForegroundColor Red }
    Write-Host ''
    Write-Host 'Add each string to all six locales, or add it to $exempt with the reason it needs none.' -ForegroundColor Yellow
    throw 'Visible XAML text is missing from the catalog.'
}

Write-Host 'Test-MissingXamlText: OK'
