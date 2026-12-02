#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$OutputPath)

$ErrorActionPreference = 'Stop'
$sourceDirectory = Join-Path $PSScriptRoot '..\src\CyberSnap'
$registry = Get-Content (Join-Path $sourceDirectory 'Services\LocalizationService.cs') -Raw -Encoding UTF8
$defaultCode = [regex]::Match($registry, 'const string DefaultLanguageCode = "([^"]+)"').Groups[1].Value
$entries = [regex]::Matches($registry, 'new\((DefaultLanguageCode|"[^"]+"), "[^"]+", "[^"]+", (?:false|true), "([^"]+)", "([^"]+)"\)')
$localeFiles = @(Get-ChildItem (Join-Path $sourceDirectory 'Localization') -Filter '*.json')
if ($entries.Count -eq 0 -or $entries.Count -ne $localeFiles.Count) {
    throw 'Every shipped language must have installer metadata in LocalizationService.'
}
$messages = [ordered]@{
    CreateShortcutGroup = 'Create shortcuts for:'
    EditorShortcut = 'Annotation Editor'
    OptionsGroup = 'Options:'
    RunAtStartup = 'Run CyberSnap when Windows starts'
    CloseBeforeUninstall = 'CyberSnap is still running. Choose Exit from the CyberSnap icon menu in the notification area, then click Retry.'
}
$languages = [Collections.Generic.List[string]]::new()
$customMessages = [Collections.Generic.List[string]]::new()
$codes = [Collections.Generic.HashSet[string]]::new()
foreach ($entry in $entries) {
    $code = if ($entry.Groups[1].Value -eq 'DefaultLanguageCode') { $defaultCode } else { $entry.Groups[1].Value.Trim('"') }
    if (-not $codes.Add($code)) { throw "Duplicate installer language: $code" }
    $name = $entry.Groups[2].Value
    $file = $entry.Groups[3].Value.Replace('\\', '\')
    $languages.Add("Name: `"$name`"; MessagesFile: `"compiler:$file`"")
    $catalog = Get-Content (Join-Path $sourceDirectory "Localization\$code.json") -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable
    $customMessages.Add("$name.CyberSnapShortcut=CyberSnap")
    foreach ($message in $messages.GetEnumerator()) {
        $translation = $catalog[$message.Value]
        if ([string]::IsNullOrWhiteSpace($translation)) {
            throw "Missing installer translation in ${code}: $($message.Value)"
        }
        $value = $translation.Replace("`r", '').Replace("`n", '%n')
        $customMessages.Add("$name.$($message.Key)=$value")
    }
}
foreach ($locale in $localeFiles) {
    if (-not $codes.Contains($locale.BaseName)) { throw "Locale missing from installer: $($locale.BaseName)" }
}
$content = @('; Generated from the app language registry and catalogs.', '[Languages]') + $languages + @('', '[CustomMessages]') + $customMessages
[IO.File]::WriteAllLines($OutputPath, $content, [Text.UTF8Encoding]::new($true))
Write-Output "Installer localization: $($entries.Count) languages, all custom messages translated."
