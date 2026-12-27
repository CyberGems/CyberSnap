<#
.SYNOPSIS
  Captures CyberSnap's floating Capture Widget expanded with every section
  visible, composited over the 1060x680 gallery backdrop.
.DESCRIPTION
  Thin wrapper around scripts\widget-capture, which stages the real
  CaptureWidgetWindow in-process, expands it, asserts every section is
  visible, and composites the panel. Settings are patched on an in-memory
  service over a temp copy of the settings file, so nothing on disk is
  modified. Refuses (nonzero exit) instead of publishing pixels whose
  content does not match the running window.

.PARAMETER Lang
  Capture language (en|es).
.PARAMETER OutDir
  Folder for capture-widget-<lang>.png (default: test-results\widget).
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
if (-not $OutDir) { $OutDir = Join-Path $root 'test-results\widget' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$proj = Join-Path $root 'scripts\widget-capture\WidgetCapture.csproj'
$exe = Join-Path $root 'scripts\widget-capture\bin\Debug\net10.0-windows10.0.19041.0\CyberSnapWidgetCapture.exe'
if (-not $SkipBuild) {
  Write-Host 'Building widget capture host (Debug)...'
  dotnet build $proj -c Debug --nologo -v q | Select-Object -Last 3
  if ($LASTEXITCODE -ne 0) { throw 'capture host build failed' }
}
if (-not (Test-Path $exe)) { throw "capture host exe not found: $exe (build first or drop -SkipBuild)" }

$out = Join-Path $OutDir ("capture-widget-{0}.png" -f $Lang)
& $exe $Lang $out
if ($LASTEXITCODE -ne 0) { throw "capture host failed with exit code $LASTEXITCODE" }
Write-Host "Captured capture-widget-$Lang.png -> $out"
