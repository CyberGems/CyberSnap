# Desktop end-to-end test for CyberSnap
#
# Starts the built app with an isolated profile and drives its real Settings
# window through UI Automation (FlaUI), then proves the change reached
# settings.json and survives a relaunch.
#
# Usage: pwsh -File scripts/Test-DesktopE2E.ps1 [-Configuration Debug]
# Requires a prior build of src/CyberSnap (the script builds it by default).
param(
    [string]$Configuration = 'Debug',
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'tests/CyberSnap.Desktop.E2E/CyberSnap.Desktop.E2E.csproj'

if (-not $SkipBuild) {
    dotnet build (Join-Path $repo 'src/CyberSnap/CyberSnap.csproj') -c $Configuration -v m
    if ($LASTEXITCODE -ne 0) { throw 'CyberSnap build failed.' }
}

dotnet run --project $project -c $Configuration
if ($LASTEXITCODE -ne 0) { throw 'Desktop E2E failed.' }
