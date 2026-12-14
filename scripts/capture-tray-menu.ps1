<#
.SYNOPSIS
  Captures CyberSnap's tray quick panel in three states (expanded, compact
  with capture modes collapsed, and minimal with every section hidden) as
  one 1060x680 gallery composite.
.DESCRIPTION
  Thin wrapper around scripts\tray-capture, which stages the real
  TrayContextMenuWindow in-process (no elevation, settings patched in
  memory only), asserts each state really collapses what it should, and
  composites all three states side by side. Refuses
  (nonzero exit) instead of publishing pixels whose content does not match
  the running window.

.PARAMETER Lang
  Capture language (en|es).
.PARAMETER OutDir
  Folder for tray-menu-<lang>.png (default: test-results\tray-menu).
.PARAMETER SkipBuild
  Skip the dotnet build step for the capture host.
#>
param(
  [ValidateSet('en', 'es')] [string]$Lang = 'en',
  [string]$OutDir = '',
  [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'test-results\tray-menu' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$proj = Join-Path $root 'scripts\tray-capture\TrayCapture.csproj'
$exe = Join-Path $root 'scripts\tray-capture\bin\Debug\net10.0-windows10.0.19041.0\CyberSnapTrayCapture.exe'
if (-not $SkipBuild) {
  Write-Host 'Building tray capture host (Debug)...'
  dotnet build $proj -c Debug --nologo -v q | Select-Object -Last 3
  if ($LASTEXITCODE -ne 0) { throw 'capture host build failed' }
}
if (-not (Test-Path $exe)) { throw "capture host exe not found: $exe (build first or drop -SkipBuild)" }

$out = Join-Path $OutDir ("tray-menu-{0}.png" -f $Lang)
& $exe $Lang $out
if ($LASTEXITCODE -ne 0) { throw "capture host failed with exit code $LASTEXITCODE" }
Write-Host "Captured tray-menu-$Lang.png -> $out"
