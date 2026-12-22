# Fails when a locale ships the English text as its value. Test-Localization.ps1
# only checks that a key exists, so an untranslated value ("Extract text from
# this image using OCR." in fr.json) passes it silently and reaches the UI.
#
# Some English text is legitimately identical in a target language: product
# names, formats, acronyms and homographs (Video, Audio, Zoom, Copy). Those live
# in the explicit allow-list below. A broad pattern would hide real defects, so
# every entry is named on purpose.
#
# Usage: pwsh -File scripts/Test-UntranslatedValues.ps1
[CmdletBinding()]
param(
    [string]$LocalesDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/CyberSnap/Localization')
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $LocalesDirectory)) {
    throw "Locales directory not found: $LocalesDirectory"
}

$englishPath = Join-Path $LocalesDirectory 'en.json'
if (-not (Test-Path -LiteralPath $englishPath)) {
    throw "English catalog not found: $englishPath"
}

function Read-Catalog([string]$path) {
    # JsonDocument, not ConvertFrom-Json: PowerShell's parser rejects this catalog
    # because it holds keys that differ only in case ("Color Picker"/"Color picker").
    $document = [System.Text.Json.JsonDocument]::Parse((Get-Content -LiteralPath $path -Raw))
    try {
        $map = [System.Collections.Generic.Dictionary[string, string]]::new()
        foreach ($property in $document.RootElement.EnumerateObject()) {
            $map[$property.Name] = $property.Value.GetString()
        }
        return $map
    }
    finally {
        $document.Dispose()
    }
}

# English text that is correct as-is in a translated locale.
$allowed = [System.Collections.Generic.HashSet[string]]::new([string[]]@(
    # Product and service names.
    'CyberSnap', 'CyberGems', 'CyberGem', 'CyberSnap {0}', 'CyberGems Share',
    'CyberSnap Share', 'Imgur', 'ImgBB', 'Imgur (optional)', 'MyMemory',
    'MyMemory (mymemory.translated.net)', '(translate.net)', 'Google Translate',
    'CyberSnap Share API key',
    # Homographs: written the same way in the shipping languages.
    'Video', 'Audio', 'Zoom', 'Pan', 'Copy', 'Edit', 'Save', 'Undo', 'Redo',
    'Discard', 'Download', 'Open', 'Paste', 'Crop', 'Confirm', 'Properties',
    'Primary', 'Secondary', 'Later', 'Screen', 'Images', 'Notifications',
    'Codes', 'Emoji', 'Endpoint', 'Barcode', 'Minute', 'Letter', 'Original',
    'Retro', 'General', 'Error', 'Color', 'No', 'Pin tool', 'Text Tool',
    'Links', 'Screenshot', 'Menu', 'Area', 'Volume', 'File', 'Password',
    'Notification', 'Pause', 'Dimensions', 'Interaction', 'Date', 'Orientation',
    'Portrait', 'Image', 'Actions', 'Confirmation', 'Annotations', 'Services',
    'Cyan', 'Orange', 'Rose', 'Standard', 'Start', 'System', 'Position',
    'Region', 'Scanner', 'Server', 'Host', 'Port', 'Webhook', 'Widget',
    'Bitrate', 'Bucket', 'Frame', 'Auto', 'Tags', 'Minimal', 'Manual',
    'Video (MP4)', 'Scrolling', 'Interface',
    # Numeric/format labels that are identical across languages.
    '16:9', '3:2', '4:3', '9:16', 'video/GIF',
    # Captcha-style count labels whose only change is the number.
    '50 captures', '100 captures', '250 captures', '500 captures', '1000 captures',
    '{0} captures', 'Capture {0}',
    # Language names and code symbologies.
    'Esperanto', 'Hindi', 'Bengali', 'Tagalog', 'Urdu', 'Catalan', 'Korean',
    'Aztec', 'Data Matrix', 'Codabar', 'PDF417', 'ITF', 'EAN-13', 'EAN-8',
    'UPC-A', 'UPC-E', 'Code 128', 'Code 39', 'Code 93', 'JSON base64',
    # Placeholder-only keys and keys whose English form is a punctuation variant
    # of an already translated sibling ("Editor..." next to "Editor").
    'Editor...', 'key 0',
    # Lowercase "notification" is the same word in French; tint id "pink" is the same word in German.
    'notification', 'pink',
    # Pure placeholders and URLs.
    'OCR {0}', 'Monitor {0} ({1})', 'Recording ready hint',
    'https://cybersnap.cybergems.org', '(optional)'
))

$english = Read-Catalog $englishPath
$problems = New-Object System.Collections.Generic.List[string]
$checked = 0

$locales = Get-ChildItem -LiteralPath $LocalesDirectory -Filter '*.json' -File |
    Where-Object { $_.BaseName -ne 'en' }

foreach ($locale in $locales) {
    $catalog = Read-Catalog $locale.FullName
    foreach ($entry in $catalog.GetEnumerator()) {
        $key = $entry.Key
        $value = $entry.Value
        if ([string]::IsNullOrEmpty($value)) { continue }

        $englishValue = $null
        if (-not $english.TryGetValue($key, [ref]$englishValue)) { continue }
        # Ordinal (case-sensitive) on purpose: a locale that capitalized the word
        # ("1 Frame" in German) did translate it, so only an exact copy counts as
        # English left behind.
        if ($value -cne $englishValue) { continue }

        $checked++
        if ($allowed.Contains($key)) { continue }
        # Acronyms, numbers, symbols and URLs need no translation.
        if ($key -match '^[A-Z0-9]{2,8}$') { continue }
        if ($key -match '^Code \d+$') { continue }
        if ($key -match '^https?://') { continue }
        if ($key -match '^[\d,.\s%×°→←↔↕-]+$') { continue }
        if ($key -match '^[\W_]+$') { continue }

        $problems.Add("$($locale.BaseName): $([char]34)$key$([char]34)")
    }
}

Write-Host "Test-UntranslatedValues: $checked identical value(s) checked"

if ($problems.Count -gt 0) {
    Write-Host ''
    Write-Host "English text shipped untranslated ($($problems.Count)):" -ForegroundColor Red
    foreach ($problem in $problems) {
        Write-Host "  $problem" -ForegroundColor Red
    }
    throw 'Translate these values, or add them to the allow-list when the text is genuinely the same.'
}

Write-Host 'Test-UntranslatedValues: OK'
