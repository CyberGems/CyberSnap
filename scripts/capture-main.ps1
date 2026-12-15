<#
.SYNOPSIS
  Captures CyberSnap's main gallery shot: the real annotation overlay over
  the exported gallery backdrop, so the pixels inside the selection are
  the backdrop's own pixels (no mismatched inner image).
.DESCRIPTION
  Thin wrapper around scripts\main-capture, which stages the real
  RegionOverlayForm over the exported screen backplate, drags the selection
  with real mouse input, adds the demo annotations through the app's own
  models, asserts the selection size and annotation count, and composites
  the overlay 1:1 over the same backplate. Refuses (nonzero exit) instead
  of publishing pixels whose content does not match the running app.

.PARAMETER Lang
  Capture language (en|es).
.PARAMETER OutDir
  Folder for main-<lang>.png (default: test-results\main).
.PARAMETER WebsiteRoot
  The _Website checkout used to export the screen backplate. Defaults to
  the sibling _Website folder next to this repo (suite layout), falling
  back to C:\CyberGems\_Website.
.PARAMETER SkipBuild
  Skip the dotnet build step for the capture host.
#>
param(
  [ValidateSet('en', 'es')] [string]$Lang = 'en',
  [string]$OutDir = '',
  [string]$WebsiteRoot = '',
  [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'test-results\main' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

if (-not $WebsiteRoot) {
  $candidate = Join-Path (Split-Path -Parent $root) '_Website'
  if (Test-Path (Join-Path $candidate 'scripts\featured\render-featured.mjs')) {
    $WebsiteRoot = $candidate
  } elseif (Test-Path 'C:\CyberGems\_Website\scripts\featured\render-featured.mjs') {
    $WebsiteRoot = 'C:\CyberGems\_Website'
  } else {
    throw "cannot locate _Website render-featured.mjs (sibling of this repo or C:\CyberGems\_Website); pass -WebsiteRoot"
  }
}
$renderFeatured = Join-Path $WebsiteRoot 'scripts\featured\render-featured.mjs'
$backplate = Join-Path $env:TEMP ("cybersnap-main-backplate-{0}.png" -f $Lang)
Push-Location $WebsiteRoot
try {
  node $renderFeatured --apps cybersnap --export-screen $backplate
  if ($LASTEXITCODE -ne 0) { throw 'export-screen backplate generation failed' }
} finally {
  Pop-Location
}

$proj = Join-Path $root 'scripts\main-capture\MainCapture.csproj'
$exe = Join-Path $root 'scripts\main-capture\bin\Debug\net10.0-windows10.0.19041.0\CyberSnapMainCapture.exe'
if (-not $SkipBuild) {
  Write-Host 'Building main capture host (Debug)...'
  dotnet build $proj -c Debug --nologo -v q | Select-Object -Last 3
  if ($LASTEXITCODE -ne 0) { throw 'capture host build failed' }
}
if (-not (Test-Path $exe)) { throw "capture host exe not found: $exe (build first or drop -SkipBuild)" }

$out = Join-Path $OutDir ("main-{0}.png" -f $Lang)
& $exe $Lang $backplate $out
if ($LASTEXITCODE -ne 0) { throw "capture host failed with exit code $LASTEXITCODE" }
Write-Host "Captured main-$Lang.png -> $out"
