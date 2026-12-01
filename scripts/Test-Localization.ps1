[CmdletBinding()]
param(
    [string]$SourceDirectory,
    [string]$LocalizationDirectory,
    [string]$BaselinePath,
    [switch]$UpdateBaseline,
    [switch]$Detailed,
    [switch]$Strict
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$defaultLocale = 'en'
$translationReferenceLocale = 'es'

if ([string]::IsNullOrWhiteSpace($SourceDirectory)) {
    $SourceDirectory = Join-Path $PSScriptRoot '..\src\CyberSnap'
}

if ([string]::IsNullOrWhiteSpace($LocalizationDirectory)) {
    $LocalizationDirectory = Join-Path $SourceDirectory 'Localization'
}

$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
$LocalizationDirectory = [IO.Path]::GetFullPath($LocalizationDirectory)
if ([string]::IsNullOrWhiteSpace($BaselinePath)) {
    $BaselinePath = Join-Path $PSScriptRoot 'LocalizationKeyBaseline.json'
}
$BaselinePath = [IO.Path]::GetFullPath($BaselinePath)

if (-not (Test-Path -LiteralPath $SourceDirectory -PathType Container)) {
    throw "Source directory not found: $SourceDirectory"
}

if (-not (Test-Path -LiteralPath $LocalizationDirectory -PathType Container)) {
    throw "Localization directory not found: $LocalizationDirectory"
}

function New-StringSet {
    # Unary comma prevents PowerShell from enumerating an empty collection into $null.
    return ,[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
}

function Add-MatchesToSet {
    param(
        [Collections.Generic.HashSet[string]]$Set,
        [string]$Text,
        [string]$Pattern,
        [switch]$DecodeXml
    )

    foreach ($match in [Text.RegularExpressions.Regex]::Matches(
        $Text,
        $Pattern,
        [Text.RegularExpressions.RegexOptions]::Singleline)) {
        $value = $match.Groups['value'].Value
        if ($DecodeXml) {
            $value = [Net.WebUtility]::HtmlDecode($value)
        }
        else {
            $value = [Text.RegularExpressions.Regex]::Unescape($value)
        }

        if (-not [string]::IsNullOrWhiteSpace($value)) {
            [void]$Set.Add($value)
        }
    }
}

function Get-Placeholders {
    param([string]$Text)

    $placeholders = [Collections.Generic.List[string]]::new()
    foreach ($match in [Text.RegularExpressions.Regex]::Matches($Text, '(?<!\{)\{\d+(?:,[^}:]+)?(?:\:[^}]+)?\}(?!\})')) {
        $normalized = [Text.RegularExpressions.Regex]::Match($match.Value, '^\{\d+').Value + '}'
        $placeholders.Add($normalized)
    }

    return @($placeholders | Sort-Object -Unique)
}

function Compare-StringArrays {
    param([string[]]$Left, [string[]]$Right)
    return [string]::Join('|', $Left) -ceq [string]::Join('|', $Right)
}

# UTF-8 text decoded as Windows-1252 and saved as UTF-8 again leaves the original
# bytes as Latin-1 letters ("Ãœber" for "Über", "â€“" for an en dash, "â”€" for a box
# drawing rule). Reversing the round trip detects it exactly: only the mojibake
# re-encodes to bytes that are valid UTF-8. Legitimate accented text does not,
# because a lone Latin-1 character is never a complete UTF-8 sequence. The
# fallbacks throw instead of substituting, so emoji and other unmappable
# characters are never mistaken for mojibake.
$cp1252 = [Text.Encoding]::GetEncoding(1252, [Text.EncoderFallback]::ExceptionFallback, [Text.DecoderFallback]::ExceptionFallback)
$strictUtf8 = [Text.UTF8Encoding]::new($false, $true)

function Test-DoubleEncoded {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return $false }
    try {
        $decoded = $strictUtf8.GetString($cp1252.GetBytes($Text))
    }
    catch {
        return $false
    }
    return -not [string]::Equals($decoded, $Text, [StringComparison]::Ordinal)
}

$explicitKeys = New-StringSet
$implicitXamlKeys = New-StringSet
$sourceEncodingProblems = [Collections.Generic.List[object]]::new()
$toastLiteralProblems = [Collections.Generic.List[object]]::new()
$toastLiteralCandidates = [ordered]@{}
$statusLiteralProblems = [Collections.Generic.List[object]]::new()
$statusLiteralCandidates = [ordered]@{}
$confirmLiteralProblems = [Collections.Generic.List[object]]::new()
$confirmLiteralCandidates = [ordered]@{}
$a11yLiteralProblems = [Collections.Generic.List[object]]::new()
$a11yLiteralCandidates = [ordered]@{}
$propLiteralProblems = [Collections.Generic.List[object]]::new()
$propLiteralCandidates = [ordered]@{}
$toolTipLiteralProblems = [Collections.Generic.List[object]]::new()
$toolTipLiteralCandidates = [ordered]@{}
$noticeLiteralProblems = [Collections.Generic.List[object]]::new()
$sourceFiles = Get-ChildItem -LiteralPath $SourceDirectory -Recurse -File |
    Where-Object { $_.Extension -in '.cs', '.xaml' }

# Helpers such as SetGeneralPreferenceStatus(string message) push their argument
# straight into a TextBlock, so a literal call site renders English in every
# locale and never passes through a Translate(...) call the guard can see.
# Discover them by body: a private void method taking one string and assigning
# it to a .Text property is status-label plumbing, not business logic.
function Get-StatusHelperNames {
    param([string[]]$Texts)
    $names = New-StringSet
    foreach ($text in $Texts) {
        foreach ($match in [Text.RegularExpressions.Regex]::Matches(
            $text,
            'private\s+(?:static\s+)?void\s+(?<name>Set\w*Status)\s*\(\s*string\s+\w+\s*\)\s*\r?\n\s*\{\s*\r?\n(?<body>(?:[^\r\n]*\r?\n){0,8}?)\s*\}')) {
            if ($match.Groups['body'].Value -match '\.Text\s*=') {
                [void]$names.Add($match.Groups['name'].Value)
            }
        }
    }
    return ,$names
}

# SettingsSchemaCatalog lives in the AppModel project, outside $SourceDirectory,
# but Settings search translates its titles and descriptions at runtime with
# LocalizationService.Translate(page.Title) and friends. The literals never sit
# inside a Translate(...) call, so without this scan they silently ship in
# English in every locale.
$schemaCatalogPath = Join-Path $SourceDirectory '..\CyberSnap.AppModel\Settings\SettingsSchemaCatalog.cs'
if (Test-Path -LiteralPath $schemaCatalogPath -PathType Leaf) {
    $schemaText = [IO.File]::ReadAllText($schemaCatalogPath)
    Add-MatchesToSet $explicitKeys $schemaText 'new\(\s*\r?\n\s*"[a-z_]+",\s*\r?\n\s*"(?<value>[^"]+)"'
    Add-MatchesToSet $explicitKeys $schemaText 'new\(\s*\r?\n\s*"[a-z_]+",\s*\r?\n\s*"[^"]+",\s*\r?\n\s*"(?<value>[^"]+)"'
    Add-MatchesToSet $explicitKeys $schemaText 'SettingsSectionDefinition\(\s*"[a-z_]+",\s*"(?<value>[^"]+)"'
    Add-MatchesToSet $explicitKeys $schemaText 'SettingsSectionDefinition\(\s*"[a-z_]+",\s*"[^"]+",\s*"(?<value>[^"]+)"'
    Add-MatchesToSet $explicitKeys $schemaText 'SettingDefinition\(\s*"[a-z_]+",\s*"(?<value>[^"]+)"'
    Add-MatchesToSet $explicitKeys $schemaText 'SettingDefinition\(\s*"[a-z_]+",\s*"[^"]+",\s*SettingsValueKind\.\w+,\s*"(?<value>[^"]+)"'
    Add-MatchesToSet $explicitKeys $schemaText 'new\(\s*"[a-z_]+",\s*"(?<value>[^"]+)"\s*\)'
}

# Status helpers need a first pass: the literal call sites live in the same files,
# but the method bodies that identify them can appear anywhere in the file, and a
# single-file scan would miss a call above its definition.
$sourceTexts = @{}
foreach ($file in $sourceFiles) {
    if ($file.Extension -eq '.cs') {
        $sourceTexts[$file.FullName] = [IO.File]::ReadAllText($file.FullName)
    }
}
$statusHelpers = Get-StatusHelperNames @($sourceTexts.Values)

foreach ($file in $sourceFiles) {
    # Reuse the text read for the status-helper pass instead of hitting the disk
    # again; every source file is scanned by five independent checks.
    $text = if ($sourceTexts.ContainsKey($file.FullName)) {
        $sourceTexts[$file.FullName]
    }
    else {
        [IO.File]::ReadAllText($file.FullName)
    }

    # The same mis-decode damages comments and exception messages in code, where
    # it is invisible to every string-extraction pattern below. Exception text
    # reaches error toasts, so mojibake there is a user-visible defect.
    $lineNumber = 0
    foreach ($line in $text -split "\r?\n") {
        $lineNumber++
        if (Test-DoubleEncoded $line) {
            $sourceEncodingProblems.Add([pscustomobject]@{
                File = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
                Line = $lineNumber
                Text = $line.Trim()
            })
        }
    }

    if ($file.Extension -eq '.cs') {
        Add-MatchesToSet $explicitKeys $text 'LocalizationService\.Translate\(\s*"(?<value>(?:[^"\\]|\\.)*)"'
        # Two-argument overload: Translate(language, "text"). Without this the key is
        # invisible to the guard, which is how the video trimmer confirmations went
        # missing from every locale.
        Add-MatchesToSet $explicitKeys $text 'LocalizationService\.Translate\(\s*[^,()"]+,\s*"(?<value>(?:[^"\\]|\\.)*)"'
        # Files that define T("text") => LocalizationService.Translate(text) route the
        # same keys through a helper, so the calls above never see them. The tray menu
        # items were missing from four locales for exactly this reason.
        if ($text -match '(?m)^\s*(?:private|internal|public|protected)?\s*static\s+string\s+T\s*\(\s*string\s+\w+\s*\)\s*=>\s*LocalizationService\.Translate\(') {
            Add-MatchesToSet $explicitKeys $text '(?<![\w.])T\(\s*"(?<value>(?:[^"\\]|\\.)*)"\s*\)'
        }
        Add-MatchesToSet $explicitKeys $text 'WindowTitles\.(?:Taskbar|ApplyTaskbar)\([^,\r\n]*,?\s*"(?<value>(?:[^"\\]|\\.)*)"'

        # Helpers that translate a literal argument at runtime. The call site looks
        # like plain English, so none of the patterns above see the key: this is how
        # the Gallery empty states and preference labels shipped untranslated.
        Add-MatchesToSet $explicitKeys $text 'ShowHistoryEmptyState\(\s*"(?<value>(?:[^"\\]|\\.)*)"'
        Add-MatchesToSet $explicitKeys $text 'ShowHistoryEmptyState\(\s*"(?:[^"\\]|\\.)*"\s*,\s*"(?<value>(?:[^"\\]|\\.)*)"'
        Add-MatchesToSet $explicitKeys $text 'Update(?:History|ImageSearch|Recording)Preference\(\s*"(?:[^"\\]|\\.)*"\s*,\s*"(?<value>(?:[^"\\]|\\.)*)"'
        Add-MatchesToSet $explicitKeys $text 'UpdateToolsPreference\(\s*"(?<value>(?:[^"\\]|\\.)*)"'

        # Toast text reaches the user directly. A literal or interpolated argument
        # bypasses Translate and ships in English in every locale, which is how the
        # capture failure toasts, the color toasts and the runtime warning were lost.
        # The text positions depend on the overload:
        #   Show(title, body, filePath)                  -> 1, 2
        #   ShowError(title, body, filePath)             -> 1, 2
        #   ShowEncodingWait(title, body)                -> 1, 2
        #   ShowWithColor(title, body, color, flag)      -> 1, 2
        #   ShowInlinePreview(preview, title, body, ...) -> 2, 3
        # Everything else (file paths, colors, bitmaps, flags, exception text) is
        # data, not display copy, so it is never required to be a catalog key.
        $textArgumentIndexes = @{
            Show              = @(1, 2)
            ShowError         = @(1, 2)
            ShowEncodingWait  = @(1, 2)
            ShowWithColor     = @(1, 2)
            ShowInlinePreview = @(2, 3)
        }
        foreach ($match in [Text.RegularExpressions.Regex]::Matches(
            $text,
            'ToastWindow\.(?<method>Show|ShowError|ShowWithColor|ShowInlinePreview|ShowEncodingWait)\s*\((?<args>[^;]*?)\)\s*;',
            [Text.RegularExpressions.RegexOptions]::Singleline)) {
            $args = $match.Groups['args'].Value
            $positions = $textArgumentIndexes[$match.Groups['method'].Value]
            $split = [Text.RegularExpressions.Regex]::Split($args, ',(?=(?:[^"]*"[^"]*")*[^"]*$)')
            for ($i = 0; $i -lt $split.Count; $i++) {
                # $positions is one-based and stored as strings by PowerShell.
                if ($i + 1 -notin @($positions | ForEach-Object { [int]$_ })) { continue }
                $arg = $split[$i].Trim()
                if ($arg -match '^(?<value>"(?:[^"\\]|\\.)*")$') {
                    $literal = [Text.RegularExpressions.Regex]::Unescape($Matches['value'].Trim('"'))
                    if (-not [string]::IsNullOrWhiteSpace($literal)) {
                        # A literal that matches a catalog key still renders translated:
                        # LocalizationService.ApplyTo walks the visual tree and the
                        # catalog lookup is by English text. Only a literal with no key
                        # is a real gap, so record it and let the key check decide.
                        $toastLiteralCandidates[$literal] = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
                    }
                }
                elseif ($arg -match '^\$"') {
                    # Interpolated text can never match a catalog key. Only flag it when
                    # real English words remain after the placeholders are removed:
                    # $"{label} failed" carries "failed", while $"{message}\n{ex.Message}"
                    # and $"#{hexBare}" are pure assembly or formatting.
                    $inner = $arg.Substring(2, $arg.Length - 3)
                    $skeleton = [Text.RegularExpressions.Regex]::Replace($inner, '\{[^{}]*\}', ' ')
                    $skeleton = $skeleton -replace '\\[nrt]', ' '
                    if ($skeleton -match '(?i)\b[A-Za-z]{3,}\b') {
                        $toastLiteralProblems.Add([pscustomobject]@{
                            File = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
                            Literal = $arg
                        })
                    }
                }
            }
        }

        # Status labels: the helper writes straight to a TextBlock, so only a
        # literal with a catalog key or an explicit Translate(...) renders
        # translated. Interpolated text is judged the same way as toast text.
        if ($statusHelpers.Count -gt 0) {
            $helperNames = ($statusHelpers | ForEach-Object { [Text.RegularExpressions.Regex]::Escape($_) }) -join '|'
            $helperPattern = '(?<![\w.])(?:' + $helperNames + ')\s*\(\s*(?<arg>[^;]*?)\)\s*;'
            foreach ($match in [Text.RegularExpressions.Regex]::Matches($text, $helperPattern, [Text.RegularExpressions.RegexOptions]::Singleline)) {
                $arg = $match.Groups['arg'].Value.Trim()
                if ($arg -match '^(?<value>"(?:[^"\\]|\\.)*")$') {
                    $literal = [Text.RegularExpressions.Regex]::Unescape($Matches['value'].Trim('"'))
                    if (-not [string]::IsNullOrWhiteSpace($literal)) {
                        $statusLiteralCandidates[$literal] = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
                    }
                }
                elseif ($arg -match '^\$"') {
                    $inner = $arg.Substring(2, $arg.Length - 3)
                    $skeleton = [Text.RegularExpressions.Regex]::Replace($inner, '\{[^{}]*\}', ' ')
                    if ($skeleton -match '(?i)\b[A-Za-z]{3,}\b') {
                        $statusLiteralProblems.Add([pscustomobject]@{
                            File = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
                            Literal = $arg
                        })
                    }
                }
            }
        }

        # ThemedConfirmDialog.Confirm/Alert/SavePrompt translate title, message and
        # button text inside Show(...), but only for strings that already exist as
        # catalog keys. A literal without a key falls back to the input, so the
        # dialog renders English in every locale. Owner is argument 1; title and
        # message are arguments 2 and 3.
        foreach ($match in [Text.RegularExpressions.Regex]::Matches(
            $text,
            'ThemedConfirmDialog\.(?:Confirm|Alert|SavePrompt)\s*\((?<args>[^;]*?)\)\s*;',
            [Text.RegularExpressions.RegexOptions]::Singleline)) {
            $split = [Text.RegularExpressions.Regex]::Split($match.Groups['args'].Value, ',(?=(?:[^"]*"[^"]*")*[^"]*$)')
            for ($i = 1; $i -lt [Math]::Min(3, $split.Count); $i++) {
                $arg = $split[$i].Trim()
                if ($arg -match '^(?<value>"(?:[^"\\]|\\.)*")$') {
                    $literal = [Text.RegularExpressions.Regex]::Unescape($Matches['value'].Trim('"'))
                    if (-not [string]::IsNullOrWhiteSpace($literal)) {
                        $confirmLiteralCandidates[$literal] = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
                    }
                }
            }
        }

        # Accessibility text set from code. ApplyTo only translates an
        # AutomationProperties value when the value is itself an English catalog
        # key, so a literal without one stays English for screen readers even
        # though the XAML coverage is complete. One hop through a local variable
        # assignment is followed, because that is how these names are usually built.
        $assignedLiterals = @{}
        foreach ($assignment in [Text.RegularExpressions.Regex]::Matches(
            $text,
            '^\s*(?:var|string)\s+(?<var>\w+)\s*=\s*"(?<literal>(?:[^"\\]|\\.)*)"\s*;',
            [Text.RegularExpressions.RegexOptions]::Multiline)) {
            $name = $assignment.Groups['var'].Value
            if (-not $assignedLiterals.ContainsKey($name)) {
                $assignedLiterals[$name] = $assignment.Groups['literal'].Value
            }
        }
        foreach ($match in [Text.RegularExpressions.Regex]::Matches(
            $text,
            'AutomationProperties\.(?:SetName|SetHelpText)\s*\((?<args>[^;]*?)\)\s*;',
            [Text.RegularExpressions.RegexOptions]::Singleline)) {
            $split = [Text.RegularExpressions.Regex]::Split($match.Groups['args'].Value, ',(?=(?:[^"]*"[^"]*")*[^"]*$)')
            if ($split.Count -lt 2) { continue }
            $arg = $split[1].Trim()
            $literal = $null
            if ($arg -match '^(?<value>"(?:[^"\\]|\\.)*")$') {
                $literal = [Text.RegularExpressions.Regex]::Unescape($Matches['value'].Trim('"'))
            }
            elseif ($arg -match '^\w+$' -and $assignedLiterals.ContainsKey($arg)) {
                $literal = $assignedLiterals[$arg]
            }
            if (-not [string]::IsNullOrWhiteSpace($literal)) {
                $a11yLiteralCandidates[$literal] = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
            }
        }

        # Text written straight into a UI property from code. ApplyTo translates
        # .Text/Content/.ToolTip/.Header only for catalog keys, so a literal without
        # one stays English. Glyphs and single symbols are icons, not copy: skip
        # values with no letters, so "›" and "\\uE74F" do not become requirements.
        foreach ($match in [Text.RegularExpressions.Regex]::Matches(
            $text,
            '\.(?:Content|ToolTip|Text|Header)\s*=\s*"(?<value>(?:[^"\\]|\\.)*)"\s*;')) {
            $literal = [Text.RegularExpressions.Regex]::Unescape($match.Groups['value'].Value)
            if ($literal -notmatch '[A-Za-zÀ-ÿ]') { continue }
            if ($literal -match '^\\u[0-9A-Fa-f]{4}$') { continue }
            $propLiteralCandidates[$literal] = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
        }
        # Banner and notice helpers take text that lands in a visible label. An
        # interpolated argument is correct when the fixed part goes through
        # Translate(...) and only values vary, as in
        # $"{Translate("Emoji size")}: {px}px". English words left outside a
        # Translate(...) call are the defect. The argument is located by hand
        # because C# interpolated strings legally contain nested quotes, which no
        # quote-based regex can follow. Position after the opening quote is already
        # inside the string, so scanning starts with $inString = $true.
        # Most files never call these helpers. Skipping the character-by-character
        # scan unless the call shape is present keeps the cost proportional to the
        # handful of files that actually contain one. Guarded with an if rather
        # than continue, so a later check appended here still runs.
        $noticePattern = '(?:ShowBanner|ShowToolBanner|ShowProgressOverlay)\s*\(\s*\$\x22'
        foreach ($noticeMatch in [Text.RegularExpressions.Regex]::Matches(
            $(if ($text -match 'ShowBanner|ShowToolBanner|ShowProgressOverlay') { $text } else { '' }),
            $noticePattern)) {
            $start = $noticeMatch.Index + $noticeMatch.Length
            $end = -1
            $pos = $start
            # Three states: literal text of the interpolated string, a {...} hole
            # holding code, and a nested string literal inside that hole. Only a
            # quote seen in the text state terminates the argument.
            $state = 'text'
            $braceDepth = 0
            $escaped = $false
            while ($pos -lt $text.Length) {
                $ch = $text[$pos]
                if ($state -eq 'text') {
                    if ($escaped) { $escaped = $false }
                    elseif ($ch -eq [char]0x5C) { $escaped = $true }
                    elseif ($ch -eq [char]0x22) { $end = $pos; break }
                    elseif ($ch -eq [char]0x7B) {
                        if ($pos + 1 -lt $text.Length -and $text[$pos + 1] -eq [char]0x7B) { $pos++ }
                        else { $state = 'hole'; $braceDepth = 1 }
                    }
                }
                elseif ($state -eq 'hole') {
                    if ($ch -eq [char]0x7B) { $braceDepth++ }
                    elseif ($ch -eq [char]0x7D) {
                        $braceDepth--
                        if ($braceDepth -eq 0) { $state = 'text' }
                    }
                    elseif ($ch -eq [char]0x22) { $state = 'nested'; $escaped = $false }
                }
                else {
                    if ($escaped) { $escaped = $false }
                    elseif ($ch -eq [char]0x5C) { $escaped = $true }
                    elseif ($ch -eq [char]0x22) { $state = 'hole' }
                }
                $pos++
            }
            if ($end -lt 0) { continue }
            $inner = $text.Substring($start, $end - $start)
            $remaining = [Text.RegularExpressions.Regex]::Replace(
                $inner,
                '(?:CyberSnap\.Services\.)?LocalizationService\.Translate\(\s*"[^"]*"\s*\)',
                ' ')
            $remaining = [Text.RegularExpressions.Regex]::Replace($remaining, '\{[^{}]*\}', ' ')
            $remaining = $remaining -replace '\\[nrt]', ' '
            if ($remaining -match '(?i)\b[A-Za-z]{3,}\b') {
                $noticeLiteralProblems.Add([pscustomobject]@{
                    File = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
                    Argument = '$"' + $inner + '"'
                    Untranslated = $remaining.Trim()
                })
            }
        }
    }
    else {
        Add-MatchesToSet $explicitKeys $text 'Services:LocalizationService\.Source(?:Text|Content|Header|ToolTip)\s*=\s*"(?<value>[^"]*)"' -DecodeXml

        # ApplyTo localizes ordinary string properties too. These are candidates rather
        # than deletion evidence: styles, bindings, markup extensions, and generated UI
        # can make static XAML analysis incomplete.
        Add-MatchesToSet $implicitXamlKeys $text '(?:Text|Content|Header|ToolTip|Title)\s*=\s*"(?<value>(?!\{)[^"]+)"' -DecodeXml

        # ToolTip without a SourceToolTip companion still renders translated when
        # ApplyTo reaches the element, because the catalog lookup is by English
        # text and XML entities are decoded on read. Flag only values that are
        # absent from the catalog once decoded.
        foreach ($match in [Text.RegularExpressions.Regex]::Matches(
            $text,
            'ToolTip\s*=\s*"(?<value>(?!\{)[^"]+)"')) {
            $decoded = [Net.WebUtility]::HtmlDecode($match.Groups['value'].Value)
            if ($decoded -match '[A-Za-zÀ-ÿ]') {
                $toolTipLiteralCandidates[$decoded] = [IO.Path]::GetRelativePath($SourceDirectory, $file.FullName)
            }
        }
    }
}

$localeFiles = @(Get-ChildItem -LiteralPath $LocalizationDirectory -Filter '*.json' -File | Sort-Object Name)
if ($localeFiles.Count -eq 0) {
    throw "No locale JSON files found in $LocalizationDirectory"
}

$locales = [ordered]@{}
$duplicateKeys = [Collections.Generic.List[object]]::new()
$invalidFiles = [Collections.Generic.List[object]]::new()

foreach ($file in $localeFiles) {
    try {
        $jsonText = [IO.File]::ReadAllText($file.FullName)
        $document = [Text.Json.JsonDocument]::Parse($jsonText)
        try {
            if ($document.RootElement.ValueKind -ne [Text.Json.JsonValueKind]::Object) {
                throw 'The JSON root must be an object.'
            }

            $values = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
            foreach ($property in $document.RootElement.EnumerateObject()) {
                if ($values.ContainsKey($property.Name)) {
                    $incomingValue = $property.Value.GetString()
                    $duplicateKeys.Add([pscustomobject]@{
                        Locale = $file.BaseName
                        Key = $property.Name
                        FirstValue = $values[$property.Name]
                        LastValue = $incomingValue
                        Conflicts = $values[$property.Name] -cne $incomingValue
                    })
                    # Match the runtime's effective last-value-wins behavior while
                    # retaining a visible structural error for the duplicate.
                    $values[$property.Name] = $incomingValue
                    continue
                }

                if ($property.Value.ValueKind -ne [Text.Json.JsonValueKind]::String) {
                    throw "Value for '$($property.Name)' must be a string."
                }

                $values.Add($property.Name, $property.Value.GetString())
            }
            $locales[$file.BaseName] = $values
        }
        finally {
            $document.Dispose()
        }
    }
    catch {
        $invalidFiles.Add([pscustomobject]@{ Locale = $file.BaseName; Error = $_.Exception.Message })
    }
}

if ($UpdateBaseline) {
    if ($invalidFiles.Count -gt 0 -or $duplicateKeys.Count -gt 0) {
        throw 'Cannot update the protected-key baseline while locale files are invalid or contain duplicate keys.'
    }

    $baselineOutput = [ordered]@{
        schemaVersion = 1
        description = 'Protected localization keys. Removing a listed key is an error; additions do not require regenerating this file.'
        locales = [ordered]@{}
    }
    foreach ($localeName in $locales.Keys) {
        $baselineOutput.locales[$localeName] = @($locales[$localeName].Keys | Sort-Object)
    }

    $baselineJson = $baselineOutput | ConvertTo-Json -Depth 4
    [IO.File]::WriteAllText($BaselinePath, $baselineJson + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
    Write-Host "Updated protected-key baseline: $BaselinePath" -ForegroundColor Green
}

$removedProtectedKeys = [Collections.Generic.List[object]]::new()
$baselineError = $null
if (Test-Path -LiteralPath $BaselinePath -PathType Leaf) {
    try {
        $baseline = [IO.File]::ReadAllText($BaselinePath) | ConvertFrom-Json
        if ($baseline.schemaVersion -ne 1 -or $null -eq $baseline.locales) {
            throw 'Unsupported or malformed baseline schema.'
        }

        foreach ($localeProperty in $baseline.locales.PSObject.Properties) {
            $localeName = $localeProperty.Name
            foreach ($protectedKey in $localeProperty.Value) {
                if (-not $locales.Contains($localeName) -or -not $locales[$localeName].ContainsKey([string]$protectedKey)) {
                    $removedProtectedKeys.Add([pscustomobject]@{
                        Locale = $localeName
                        Key = [string]$protectedKey
                    })
                }
            }
        }
    }
    catch {
        $baselineError = $_.Exception.Message
    }
}
else {
    $baselineError = "Protected-key baseline not found: $BaselinePath"
}

if (-not $locales.Contains($defaultLocale)) {
    throw "Default locale file is required: $defaultLocale.json"
}
if (-not $locales.Contains($translationReferenceLocale)) {
    throw "Translation reference locale file is required: $translationReferenceLocale.json"
}

$requiredBilingualCatalog = New-StringSet
foreach ($key in $explicitKeys) { [void]$requiredBilingualCatalog.Add($key) }
if ($locales.Contains($defaultLocale)) {
    foreach ($key in $locales[$defaultLocale].Keys) { [void]$requiredBilingualCatalog.Add($key) }
}

# Every shipped locale must cover the English catalog. Spanish is the source
# text for translating (see $referenceText below), but its retained/legacy keys
# are not part of the requirement: forcing secondary locales to translate them
# would resurrect strings that no longer exist in the interface.
$translationReferenceCatalog = $requiredBilingualCatalog

# A toast literal only renders translated if the English catalog carries it as a
# key. This check runs after the catalogs load, so the same English catalog that
# drives coverage decides which literals are real gaps.
$englishCatalog = if ($locales.Contains($defaultLocale)) { $locales[$defaultLocale] } else { $null }
foreach ($literal in $toastLiteralCandidates.Keys) {
    if ($null -eq $englishCatalog -or -not $englishCatalog.ContainsKey($literal)) {
        $toastLiteralProblems.Add([pscustomobject]@{
            File = $toastLiteralCandidates[$literal]
            Literal = $literal
        })
    }
}
foreach ($literal in $statusLiteralCandidates.Keys) {
    if ($null -eq $englishCatalog -or -not $englishCatalog.ContainsKey($literal)) {
        $statusLiteralProblems.Add([pscustomobject]@{
            File = $statusLiteralCandidates[$literal]
            Literal = $literal
        })
    }
}
foreach ($literal in $confirmLiteralCandidates.Keys) {
    if ($null -eq $englishCatalog -or -not $englishCatalog.ContainsKey($literal)) {
        $confirmLiteralProblems.Add([pscustomobject]@{
            File = $confirmLiteralCandidates[$literal]
            Literal = $literal
        })
    }
}
foreach ($literal in $a11yLiteralCandidates.Keys) {
    if ($null -eq $englishCatalog -or -not $englishCatalog.ContainsKey($literal)) {
        $a11yLiteralProblems.Add([pscustomobject]@{
            File = $a11yLiteralCandidates[$literal]
            Literal = $literal
        })
    }
}
foreach ($literal in $propLiteralCandidates.Keys) {
    if ($null -eq $englishCatalog -or -not $englishCatalog.ContainsKey($literal)) {
        $propLiteralProblems.Add([pscustomobject]@{
            File = $propLiteralCandidates[$literal]
            Literal = $literal
        })
    }
}
foreach ($literal in $toolTipLiteralCandidates.Keys) {
    if ($null -eq $englishCatalog -or -not $englishCatalog.ContainsKey($literal)) {
        $toolTipLiteralProblems.Add([pscustomobject]@{
            File = $toolTipLiteralCandidates[$literal]
            Literal = $literal
        })
    }
}

$coverage = [Collections.Generic.List[object]]::new()
$placeholderProblems = [Collections.Generic.List[object]]::new()
$blankValues = [Collections.Generic.List[object]]::new()
$encodingProblems = [Collections.Generic.List[object]]::new()
$registerProblems = [Collections.Generic.List[object]]::new()
$requiredMissingKeys = [Collections.Generic.List[object]]::new()
$unverifiedKeys = [ordered]@{}

# The German catalog addresses the reader informally ("Wähle", "Klicke"). Formal
# address drifts back in easily because it is correct German, and a single value
# then reads in a different voice from the rest of the interface.
#
# The patterns are deliberately narrow. A bare "Sie" is often the pronoun for a
# feminine noun ("die Kontur ... Sie wird nicht eingeschlossen"), which is not
# formal address. Requiring an -en verb directly before it, or the dative
# "Ihnen", or a capitalized possessive "Ihr...", leaves those sentences alone:
# in "Sie wird" and "Sie lassen" the pronoun is followed by a third-person verb.
$formalAddressPatterns = @(
    '\b[A-Za-zÄÖÜäöüß]+en\s+Sie\b'
    '\bIhnen\b'
    '\bIhr(?:e|em|en|er|es)?\b'
)

function Get-FormalAddressHits {
    param([string]$Text)
    foreach ($pattern in $formalAddressPatterns) {
        $match = [Text.RegularExpressions.Regex]::Match($Text, $pattern)
        if ($match.Success) { return $match.Value }
    }
    return $null
}

foreach ($localeName in $locales.Keys) {
    $values = $locales[$localeName]
    $isCoreLocale = $localeName -in $defaultLocale, $translationReferenceLocale
    $coverageCatalog = $requiredBilingualCatalog
    $missing = @($coverageCatalog | Where-Object { -not $values.ContainsKey($_) } | Sort-Object)
    $unverified = @($values.Keys | Where-Object { -not $coverageCatalog.Contains($_) } | Sort-Object)
    $unverifiedKeys[$localeName] = $unverified
    # A shipped locale at partial coverage is not "in progress": it renders
    # English strings inside an otherwise translated interface, which is the
    # state this guard exists to prevent. Treat every gap as a structural error.
    foreach ($missingKey in $missing) {
        $requiredMissingKeys.Add([pscustomobject]@{ Locale = $localeName; Key = $missingKey })
    }

    foreach ($entry in $values.GetEnumerator()) {
        if ([string]::IsNullOrWhiteSpace($entry.Value)) {
            $blankValues.Add([pscustomobject]@{ Locale = $localeName; Key = $entry.Key })
        }

        if ((Test-DoubleEncoded $entry.Key) -or (Test-DoubleEncoded $entry.Value)) {
            $encodingProblems.Add([pscustomobject]@{ Locale = $localeName; Key = $entry.Key; Value = $entry.Value })
        }

        if ($localeName -eq 'de') {
            $formal = Get-FormalAddressHits $entry.Value
            if ($null -ne $formal) {
                $registerProblems.Add([pscustomobject]@{
                    Key = $entry.Key
                    Match = $formal
                    Value = $entry.Value
                })
            }
        }

        $referenceText = if (-not $isCoreLocale -and $locales.Contains($translationReferenceLocale) -and $locales[$translationReferenceLocale].ContainsKey($entry.Key)) {
            $locales[$translationReferenceLocale][$entry.Key]
        }
        elseif ($locales.Contains($defaultLocale) -and $locales[$defaultLocale].ContainsKey($entry.Key)) {
            $locales[$defaultLocale][$entry.Key]
        }
        else {
            $entry.Key
        }
        $keyPlaceholders = @(Get-Placeholders $referenceText)
        $valuePlaceholders = @(Get-Placeholders $entry.Value)
        if (-not (Compare-StringArrays $keyPlaceholders $valuePlaceholders)) {
            $placeholderProblems.Add([pscustomobject]@{
                Locale = $localeName
                Key = $entry.Key
                Expected = [string]::Join(', ', $keyPlaceholders)
                Actual = [string]::Join(', ', $valuePlaceholders)
            })
        }
    }

    $coverage.Add([pscustomobject]@{
        Locale = $localeName
        Keys = $values.Count
        Missing = $missing.Count
        Unverified = $unverified.Count
        Basis = if ($isCoreLocale) { 'EN/ES core' } else { 'Spanish' }
        Coverage = if ($coverageCatalog.Count -eq 0) { '100.0%' } else { '{0:N1}%' -f ((($coverageCatalog.Count - $missing.Count) / $coverageCatalog.Count) * 100) }
    })
}

Write-Host "Localization audit (read-only)"
Write-Host "Source:  $SourceDirectory"
Write-Host "Locales: $LocalizationDirectory"
Write-Host "Protected-key baseline: $BaselinePath"
Write-Host "Runtime default locale: $defaultLocale"
Write-Host "Translation reference locale: $translationReferenceLocale"
Write-Host "Required EN/ES core: $($requiredBilingualCatalog.Count) keys ($($explicitKeys.Count) explicit source keys plus English catalog entries)"
Write-Host "Spanish translation reference: $($translationReferenceCatalog.Count) keys"
Write-Host "Implicit XAML candidates tracked separately: $($implicitXamlKeys.Count)"
Write-Host ''
$coverage | Format-Table -AutoSize

if ($invalidFiles.Count -gt 0) {
    Write-Host "`nInvalid locale files:" -ForegroundColor Red
    $invalidFiles | Format-Table -Wrap
}

if ($duplicateKeys.Count -gt 0) {
    Write-Host "`nDuplicate keys:" -ForegroundColor Red
    $duplicateKeys | Format-Table -Wrap
}

if ($null -ne $baselineError) {
    Write-Host "`nProtected-key baseline error:" -ForegroundColor Red
    Write-Host "  $baselineError"
}

if ($removedProtectedKeys.Count -gt 0) {
    Write-Host "`nRemoved protected keys:" -ForegroundColor Red
    $removedProtectedKeys | Format-Table -Wrap
    Write-Host 'Restore these keys. Baseline updates require explicit review and must never be used to hide accidental deletion.'
}

if ($blankValues.Count -gt 0) {
    Write-Host "`nBlank translations:" -ForegroundColor Yellow
    $blankValues | Format-Table -Wrap
}

if ($toolTipLiteralProblems.Count -gt 0) {
    Write-Host "`nToolTip text without a catalog key:" -ForegroundColor Red
    $toolTipLiteralProblems | Format-Table -Wrap
    Write-Host 'ApplyTo translates a ToolTip only when the decoded value is an English catalog key. Add the missing key or a Services:LocalizationService.SourceToolTip companion.'
}

if ($propLiteralProblems.Count -gt 0) {
    Write-Host "`nUI property text without a catalog key:" -ForegroundColor Red
    $propLiteralProblems | Format-Table -Wrap
    Write-Host 'ApplyTo translates .Text/Content/.ToolTip/.Header only when the value is an English catalog key. Wrap the text in LocalizationService.Translate(...) or add the missing key.'
}

if ($a11yLiteralProblems.Count -gt 0) {
    Write-Host "`nAccessibility text without a catalog key:" -ForegroundColor Red
    $a11yLiteralProblems | Format-Table -Wrap
    Write-Host 'ApplyTo translates AutomationProperties.Name/HelpText only when the value is an English catalog key. Add the missing keys so screen readers hear the selected language.'
}

if ($confirmLiteralProblems.Count -gt 0) {
    Write-Host "`nConfirmation dialog text without a catalog key:" -ForegroundColor Red
    $confirmLiteralProblems | Format-Table -Wrap
    Write-Host 'ThemedConfirmDialog translates its arguments only when the English catalog carries them as keys. Add the missing keys.'
}

if ($statusLiteralProblems.Count -gt 0) {
    Write-Host "`nStatus label text that bypasses translation:" -ForegroundColor Red
    $statusLiteralProblems | Format-Table -Wrap
    Write-Host 'These helpers assign straight to a TextBlock. Wrap the text in LocalizationService.Translate(...) and add the catalog key, or move the variable part into a {0} placeholder.'
}

if ($toastLiteralProblems.Count -gt 0) {
    Write-Host "`nToast text that bypasses translation:" -ForegroundColor Red
    $toastLiteralProblems | Format-Table -Wrap
    Write-Host 'Wrap the text in LocalizationService.Translate(...) and add the catalog key, or move the variable part into a {0} placeholder.'
}

if ($noticeLiteralProblems.Count -gt 0) {
    Write-Host "`nBanner or notice text outside Translate:" -ForegroundColor Red
    $noticeLiteralProblems | Format-Table -Wrap
    Write-Host 'Keep the fixed wording inside LocalizationService.Translate(...) and let only the values vary inside the interpolation.'
}

if ($registerProblems.Count -gt 0) {
    Write-Host "`nFormal address in the German catalog:" -ForegroundColor Red
    $registerProblems | Format-Table -Wrap
    Write-Host 'The German interface addresses the reader informally. Rewrite these values with du/du-form wording.'
}

if ($sourceEncodingProblems.Count -gt 0) {
    Write-Host "`nDouble-encoded (mojibake) text in source files:" -ForegroundColor Red
    $sourceEncodingProblems | Format-Table -Wrap
    Write-Host 'Comments and exception messages were UTF-8 decoded as Windows-1252. Re-encode the line with CP1252 and decode it as UTF-8 to restore the intended characters.'
}

if ($encodingProblems.Count -gt 0) {
    Write-Host "`nDouble-encoded (mojibake) text:" -ForegroundColor Red
    $encodingProblems | Format-Table -Wrap
    Write-Host 'These values were UTF-8 decoded as Windows-1252. Re-encode the value with CP1252 and decode it as UTF-8 to restore the intended characters.'
}

if ($placeholderProblems.Count -gt 0) {
    Write-Host "`nPlaceholder mismatches:" -ForegroundColor Red
    $placeholderProblems | Format-Table -Wrap
}

if ($requiredMissingKeys.Count -gt 0) {
    Write-Host "`nMissing required English/Spanish keys:" -ForegroundColor Red
    $requiredMissingKeys | Format-Table -Wrap
}

if ($Detailed) {
foreach ($localeName in @('en', 'es')) {
    if (-not $locales.Contains($localeName)) { continue }

    $missing = @($requiredBilingualCatalog | Where-Object { -not $locales[$localeName].ContainsKey($_) } | Sort-Object)
    if ($missing.Count -gt 0) {
        Write-Host "`n$localeName missing catalog candidates ($($missing.Count)):" -ForegroundColor Yellow
        $missing | ForEach-Object { Write-Host "  $_" }
    }

    $unverified = $unverifiedKeys[$localeName]
    if ($unverified.Count -gt 0) {
        Write-Host "`n$localeName retained/unverified keys ($($unverified.Count)):" -ForegroundColor Cyan
        Write-Host '  These may be dynamic or legacy. The audit never treats them as safe to delete.'
        $unverified | ForEach-Object { Write-Host "  $_" }
    }
}
}

$baselineFailureCount = if ($null -eq $baselineError) { 0 } else { 1 }

# Consolidated summary. The per-category tables above are detailed on purpose,
# but scanning several of them to learn what failed is slow during review. This
# lists only the categories that fired, with the same counts used for the exit
# code, so the total here always equals $hardFailureCount.
$failureCategories = [ordered]@{
    'Invalid locale file'                = $invalidFiles.Count
    'Duplicate keys'                     = $duplicateKeys.Count
    'Blank translations'                 = $blankValues.Count
    'Placeholder mismatches'             = $placeholderProblems.Count
    'Missing EN/ES keys'                 = $requiredMissingKeys.Count
    'Removed protected keys'             = $removedProtectedKeys.Count
    'Protected-key baseline error'       = $baselineFailureCount
    'Double-encoded locale values'       = $encodingProblems.Count
    'Double-encoded source text'         = $sourceEncodingProblems.Count
    'Formal German address'              = $registerProblems.Count
    'Toast text not translated'          = $toastLiteralProblems.Count
    'Status label not translated'        = $statusLiteralProblems.Count
    'Confirmation dialog text'           = $confirmLiteralProblems.Count
    'Accessibility text'                 = $a11yLiteralProblems.Count
    'UI property text'                   = $propLiteralProblems.Count
    'ToolTip text'                       = $toolTipLiteralProblems.Count
    'Banner text outside Translate'      = $noticeLiteralProblems.Count
}

$hardFailureCount = ($failureCategories.Values | Where-Object { $_ -gt 0 } | Measure-Object -Sum).Sum
if ($null -eq $hardFailureCount) { $hardFailureCount = 0 }

if ($hardFailureCount -gt 0) {
    # Shared contract with the suite's other localization guards: the Node version
    # lives in CyberPaste's scripts/check-i18n.cjs (printFailureSummary). Both print
    # "Localization: N problem(s) found:" followed by "  <category padded to 32> N",
    # most frequent first. Keep the shape identical when editing either one, so a
    # reviewer reads the same block in every repository.
    Write-Host "`nLocalization: $hardFailureCount problem(s) found:" -ForegroundColor Red
    $ordered = $failureCategories.GetEnumerator() |
        Where-Object { $_.Value -gt 0 } |
        Sort-Object -Property Value -Descending
    foreach ($category in $ordered) {
        Write-Host ("  {0,-32} {1}" -f $category.Key, $category.Value) -ForegroundColor Red
    }
}

if ($Strict -and $hardFailureCount -gt 0) {
    Write-Error "Localization audit found $hardFailureCount structural error(s). Every shipped locale must cover the English catalog in full, without double-encoded text; retained/unverified keys are reported but never required."
    exit 1
}

Write-Host "`nStructural errors: $hardFailureCount"
Write-Host 'Missing EN/ES keys are errors. Incomplete secondary locales and retained/unverified keys are warnings; no category authorizes deletion.'
