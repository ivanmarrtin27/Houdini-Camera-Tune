#Requires -Version 5.1
<#
.SYNOPSIS
  Publish Camera Tune as a self-contained win-x64 folder (no .NET install on target PC).

.DESCRIPTION
  Single-folder publish (not single-file) so WebView2 assets and native runtimes
  resolve reliably next to CameraTune.exe. No Visual Studio C++ Build Tools required —
  only the .NET 8 SDK on the build machine.

.EXAMPLE
  .\scripts\publish.ps1
  .\scripts\publish.ps1 -Output D:\Dist\CameraTune
#>
param(
  [ValidateSet("Debug", "Release")]
  [string]$Configuration = "Release",
  [string]$Output = ""
)

$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "src\CameraTune\CameraTune.csproj"

if (-not (Test-Path $project)) {
  throw "Project not found: $project"
}

if ([string]::IsNullOrWhiteSpace($Output)) {
  $Output = Join-Path $root "publish\win-x64"
}

$vendorHands = Join-Path $root "src\CameraTune\Assets\HandTracking\vendor\hands\hands.js"
$vendorLandmark = Join-Path $root "src\CameraTune\Assets\HandTracking\vendor\hands\hand_landmark_full.tflite"
if (-not (Test-Path $vendorHands) -or -not (Test-Path $vendorLandmark)) {
  Write-Warning "Vendored MediaPipe Hands incomplete. Running scripts/vendor-hands.ps1 ..."
  & (Join-Path $PSScriptRoot "vendor-hands.ps1")
}

Write-Host "Publishing Camera Tune ($Configuration, win-x64, self-contained)..."
Write-Host "  Project: $project"
Write-Host "  Output:  $Output"

dotnet publish $project `
  -c $Configuration `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=false `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None `
  -p:DebugSymbols=false `
  -o $Output

if ($LASTEXITCODE -ne 0) {
  throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$exe = Join-Path $Output "CameraTune.exe"
$assets = Join-Path $Output "Assets\HandTracking\index.html"
$vendor = Join-Path $Output "Assets\HandTracking\vendor\hands\hands.js"
$landmark = Join-Path $Output "Assets\HandTracking\vendor\hands\hand_landmark_full.tflite"

Write-Host ""
Write-Host "Publish OK."
Write-Host "  Exe:    $exe"
if (Test-Path $assets) {
  Write-Host "  Assets: Assets/HandTracking present"
} else {
  Write-Warning "HandTracking assets missing in output — check Content CopyToOutputDirectory."
}
if ((Test-Path $vendor) -and (Test-Path $landmark)) {
  Write-Host "  Vendor: MediaPipe Hands + landmark models present (offline-capable)"
} elseif (Test-Path $vendor) {
  Write-Warning "Vendored Hands JS present but hand_landmark_full.tflite missing — run vendor-hands.ps1."
} else {
  Write-Warning "Vendored Hands missing in output — tracking may need CDN."
}

Write-Host ""
Write-Host "Run locally:"
Write-Host "  & `"$exe`""
Write-Host ""
Write-Host "Copy the whole folder to another Windows 10/11 PC (WebView2 Runtime usually preinstalled)."
Write-Host "Target PC does NOT need the .NET SDK or C++ Build Tools."
