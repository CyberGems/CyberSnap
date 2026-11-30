# Fails when user-facing text is written inline instead of going through the
# localization catalog. The catalog guards (Test-Localization.ps1) only check
# locale files, so they cannot see English literals hardcoded in C#: those ship
# untranslated to every language. This catches that class of defect.
#
# Usage: pwsh -File scripts/Test-HardcodedUiText.ps1
[CmdletBinding()]
param(
    [string]$SourceRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/CyberSnap')
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $SourceRoot)) {
    throw "Source root not found: $SourceRoot"
}

# Call sites that must always receive localized text. Each pattern captures the
# first string argument, which is where the message lives.
$callPatterns = @(
    # Toast title and body shown to the user.
    @{ Name = 'ToastWindow.ShowError';  Pattern = 'ToastWindow\.ShowError\(\s*(?:\$)?"(?<text>[^"]+)"' }
    @{ Name = 'ToastWindow.ShowInfo';   Pattern = 'ToastWindow\.ShowInfo\(\s*(?:\$)?"(?<text>[^"]+)"' }
    @{ Name = 'ToastWindow.ShowSuccess'; Pattern = 'ToastWindow\.ShowSuccess\(\s*(?:\$)?"(?<text>[^"]+)"' }
    # Inline status rows in the settings and OCR surfaces.
    @{ Name = 'SetToastPreferenceStatus';    Pattern = 'SetToastPreferenceStatus\(\s*(?:\$)?"(?<text>[^"]+)"' }
    @{ Name = 'SetTranslationPreferenceStatus'; Pattern = 'SetTranslationPreferenceStatus\(\s*(?:\$)?"(?<text>[^"]+)"' }
    # Interpolated labels passed to helpers that render them into messages.
    @{ Name = 'UpdateToastPreference label'; Pattern = 'UpdateToastPreference\(\s*"[^"]*",\s*"(?<text>[^"]+)"' }
    @{ Name = 'UpdateTranslationPreference label'; Pattern = 'UpdateTranslationPreference\(\s*"[^"]*",\s*"(?<text>[^"]+)"' }
    # Accessible names and help text. UI Automation reads these, and code that
    # assigns them runs after ApplyTo, so a bare literal is final and stays
    # English in every language.
    @{ Name = 'AutomationProperties.SetName';     Pattern = 'AutomationProperties\.SetName\([^,()]+,\s*(?:\$)?"(?<text>[^"]+)"' }
    @{ Name = 'AutomationProperties.SetHelpText'; Pattern = 'AutomationProperties\.SetHelpText\([^,()]+,\s*(?:\$)?"(?<text>[^"]+)"' }
    # Literal tooltips assigned in code. ApplyTo walks the visual tree but it
    # only covers XAML ToolTip attributes (and only when their value is an
    # English catalog key). A literal set from C# bypasses that path entirely.
    @{ Name = 'ToolTip property';                 Pattern = '\.ToolTip\s*=\s*(?:\$)?"(?<text>[^"]+)"' }
    @{ Name = 'ToolTipService.SetToolTip';        Pattern = 'ToolTipService\.SetToolTip\([^,()]+,\s*(?:\$)?"(?<text>[^"]+)"' }
)

# A short allow-list of values that are legitimately not translated because they
# are product names, formats or symbols. Keep it explicit and tiny: a broad
# pattern here would hide exactly the defects this guard exists to catch.
$allowed = @(
    'CyberSnap',
    'CyberGems'
)

$enPath = Join-Path $SourceRoot 'Localization/en.json'
if (-not (Test-Path -LiteralPath $enPath)) {
    throw "English catalog not found: $enPath"
}
# JsonDocument instead of ConvertFrom-Json: PowerShell's parser is case-insensitive
# and rejects this catalog because it holds distinct keys that differ only in case
# ("Color Picker" and "Color picker"). The .NET parser keeps them apart.
$catalog = @{}
$document = [System.Text.Json.JsonDocument]::Parse((Get-Content -LiteralPath $enPath -Raw))
try {
    foreach ($property in $document.RootElement.EnumerateObject()) {
        $catalog[$property.Name] = $property.Value.GetString()
    }
}
finally {
    $document.Dispose()
}

$files = Get-ChildItem -LiteralPath $SourceRoot -Recurse -Filter '*.cs' -File
$problems = New-Object System.Collections.Generic.List[string]
$checked = 0

foreach ($file in $files) {
    $lines = Get-Content -LiteralPath $file.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match '^\s*//') { continue }

        foreach ($call in $callPatterns) {
            if ($line -notmatch $call.Pattern) { continue }
            $text = $Matches['text']
            $checked++

            # Wrapped in Translate(...) or string.Format(Translate(...)) on the
            # same line: already localized, nothing to report.
            if ($line -match 'LocalizationService\.Translate') { continue }
            if ($allowed -contains $text) { continue }

            # An interpolated string whose only literal text is separators
            # ("{0}: {1}", "{a}. {b}") carries no words, so there is nothing to
            # translate. The values inside it are checked where they are set.
            $withoutPlaceholders = [regex]::Replace($text, '\{[^{}]*\}', '')
            if ($withoutPlaceholders -notmatch '[A-Za-zÀ-ÿ]') { continue }

            # A literal that exists as a catalog key is a translation waiting to
            # be wired up; one that does not exist is an untranslatable string.
            if (-not $catalog.ContainsKey($text)) {
                $problems.Add("$($file.Name):$($i + 1)  no catalog key  $([char]34)$text$([char]34)")
            } else {
                $problems.Add("$($file.Name):$($i + 1)  key exists but not wired  $([char]34)$text$([char]34)")
            }
        }
    }
}

Write-Host "Test-HardcodedUiText: $checked inline string(s) checked across $($files.Count) file(s)"

if ($problems.Count -gt 0) {
    Write-Host ''
    Write-Host "Inline user-facing text found ($($problems.Count)):" -ForegroundColor Red
    foreach ($problem in $problems) {
        Write-Host "  $problem" -ForegroundColor Red
    }
    throw 'Wrap the text above in LocalizationService.Translate(...) and add the key to every locale.'
}

Write-Host 'Test-HardcodedUiText: OK'
