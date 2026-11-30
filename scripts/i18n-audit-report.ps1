# Read-only i18n audit report for CyberSnap.
# Reports catalog drift and near-duplicate key families without modifying files.
#
# Usage:
#   pwsh -File scripts/i18n-audit-report.ps1
#   pwsh -File scripts/i18n-audit-report.ps1 -OutFile artifacts/i18n-audit.txt
[CmdletBinding()]
param(
    [string]$SourceRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src/CyberSnap'),
    [string]$LocalizationDirectory,
    [string]$OutFile
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($LocalizationDirectory)) {
    $LocalizationDirectory = Join-Path $SourceRoot 'Localization'
}
$LocalizationDirectory = [IO.Path]::GetFullPath($LocalizationDirectory)
if (-not (Test-Path -LiteralPath $LocalizationDirectory -PathType Container)) {
    throw "Localization directory not found: $LocalizationDirectory"
}

function Read-Catalog([string]$path) {
    $doc = [System.Text.Json.JsonDocument]::Parse((Get-Content -LiteralPath $path -Raw))
    try {
        $map = [ordered]@{}
        foreach ($p in $doc.RootElement.EnumerateObject()) {
            $map[$p.Name] = $p.Value.GetString()
        }
        return $map
    }
    finally { $doc.Dispose() }
}

function Normalize-DupeKey([string]$k) {
    $n = [regex]::Replace($k.Trim(), '\s+', ' ')
    $n = [regex]::Replace($n, '[.!?…]+$', '').Trim()
    return $n.ToLowerInvariant()
}

$locales = @('en','es','de','fr','it','pt-BR')
$cats = @{}
foreach ($l in $locales) {
    $p = Join-Path $LocalizationDirectory ($l + '.json')
    if (-not (Test-Path -LiteralPath $p)) { throw "Missing locale: $p" }
    $cats[$l] = Read-Catalog $p
}

$report = New-Object System.Collections.Generic.List[string]
function Add-Line([string]$s = '') { $script:report.Add($s) }

Add-Line 'CyberSnap i18n audit (read-only)'
Add-Line "Generated: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss K')"
Add-Line "Locales: $($locales -join ', ')"
Add-Line ''

# Key coverage
Add-Line '== Key coverage =='
$enKeys = @($cats['en'].Keys)
foreach ($l in $locales) {
    $keys = @($cats[$l].Keys)
    $missing = @($enKeys | Where-Object { -not $cats[$l].Contains($_) })
    $extra = @($keys | Where-Object { -not $cats['en'].Contains($_) })
    Add-Line ("{0}: {1} keys, missing_vs_en={2}, extra_vs_en={3}" -f $l, $keys.Count, $missing.Count, $extra.Count)
}
Add-Line ''

# Extra keys
Add-Line '== Extra keys vs en.json =='
foreach ($l in $locales) {
    if ($l -eq 'en') { continue }
    $extra = @($cats[$l].Keys | Where-Object { -not $cats['en'].Contains($_) })
    Add-Line ("-- {0} ({1}) --" -f $l, $extra.Count)
    foreach ($k in $extra) {
        $v = $cats[$l][$k]
        $preview = if ($v.Length -gt 80) { $v.Substring(0,80) + '...' } else { $v }
        Add-Line ("  " + ($k | ConvertTo-Json -Compress) + " => " + ($preview | ConvertTo-Json -Compress))
    }
}
Add-Line ''

# Near-duplicate live groups
Add-Line '== Near-duplicate key families with live source usage =='
Add-Line 'Normalization: trim, collapse whitespace, strip trailing .!?…, case-insensitive.'
Add-Line 'Groups where no variant appears in src/**/*.cs or src/**/*.xaml are omitted.'
Add-Line ''

$groups = @{}
foreach ($k in $enKeys) {
    $n = Normalize-DupeKey $k
    if (-not $groups.ContainsKey($n)) { $groups[$n] = New-Object System.Collections.Generic.List[string] }
    $groups[$n].Add($k)
}

# Build source corpus for hit counting (read-only).
$srcFiles = Get-ChildItem -LiteralPath $SourceRoot -Recurse -File -Include *.cs,*.xaml |
    Where-Object { $_.FullName -notmatch '[\/]bin[\/]|[\/]obj[\/]' }
$corpus = ($srcFiles | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw }) -join "`n"

$live = @()
foreach ($entry in $groups.GetEnumerator()) {
    $ks = @($entry.Value)
    if ($ks.Count -lt 2) { continue }
    $rows = @()
    $anyLive = $false
    foreach ($k in $ks) {
        $needle = '"' + $k.Replace('\','\').Replace('"','\"') + '"'
        # simple count; sufficient for audit report
        $count = 0
        $idx = 0
        while (($idx = $corpus.IndexOf($needle, $idx, [StringComparison]::Ordinal)) -ge 0) { $count++; $idx += $needle.Length }
        if ($count -gt 0) { $anyLive = $true }
        $rows += [pscustomobject]@{ Key = $k; Count = $count }
    }
    if ($anyLive) { $live += [pscustomobject]@{ Norm = $entry.Key; Rows = $rows } }
}
$live = $live | Sort-Object { -@($_.Rows).Count }, { $_.Norm }
Add-Line ("Live groups: {0}" -f $live.Count)
foreach ($g in $live) {
    Add-Line '---'
    foreach ($r in $g.Rows) {
        Add-Line ("  {0,4}  {1}" -f $r.Count, ($r.Key | ConvertTo-Json -Compress))
    }
}

$text = $report -join [Environment]::NewLine
if ($OutFile) {
    $dir = Split-Path -Parent $OutFile
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    Set-Content -LiteralPath $OutFile -Value $text -Encoding UTF8
    Write-Host "Wrote $OutFile"
} else {
    Write-Host $text
}
