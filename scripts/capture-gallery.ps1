<#
.SYNOPSIS
  Captures CyberSnap gallery views (history, ocr, video-trimmer, video-record, about)
  inside an isolated temp profile via CYBERSNAP_USER_DATA_DIR.
#>
param(
  [Parameter(Mandatory)]
  [ValidateSet('history', 'ocr', 'video-trimmer', 'video-record', 'about', 'settings', 'achievements')]
  [string]$View,
  [ValidateSet('en', 'es')]
  [string]$Lang = 'en',
  [string]$OutDir = '',
  [string]$BasePng = '',
  [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root "artifacts\$View" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$proj = Join-Path $root 'scripts\gallery-capture\GalleryCapture.csproj'
$exe = Join-Path $root 'scripts\gallery-capture\bin\Debug\net10.0-windows10.0.19041.0\CyberSnapGalleryCapture.exe'
if (-not $SkipBuild) {
  Write-Host 'Building gallery capture host (Debug)...'
  dotnet build $proj -c Debug --nologo -v q | Select-Object -Last 3
  if ($LASTEXITCODE -ne 0) { throw 'gallery capture host build failed' }
}
if (-not (Test-Path $exe)) { throw "capture host exe not found: $exe (build first or drop -SkipBuild)" }

$out = Join-Path $OutDir ("{0}-{1}.png" -f $View, $Lang)
if ($BasePng) {
  & $exe $View $Lang $out $BasePng
} else {
  & $exe $View $Lang $out
}
if ($LASTEXITCODE -ne 0) { throw "gallery capture host failed with exit code $LASTEXITCODE" }
Write-Host "Captured $View-$Lang.png -> $out"
