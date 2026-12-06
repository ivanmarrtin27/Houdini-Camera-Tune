#Requires -Version 5.1
<#
.SYNOPSIS
  Download pinned MediaPipe Hands + drawing_utils into Assets/HandTracking/vendor.
#>
$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
$base = Join-Path $root "src\CameraTune\Assets\HandTracking"
$hands = Join-Path $base "vendor\hands"
$draw = Join-Path $base "vendor\drawing_utils"

New-Item -ItemType Directory -Force -Path $hands | Out-Null
New-Item -ItemType Directory -Force -Path $draw | Out-Null

# Runtime WASM/JS + graph. Landmark .tflite files are REQUIRED by Hands.initialize()
# (modelComplexity 0 → lite, 1 → full) and are fetched via locateFile — not in packed .data.
$handsFiles = @(
  "hands.js",
  "hands_solution_packed_assets_loader.js",
  "hands_solution_simd_wasm_bin.js",
  "hands_solution_wasm_bin.js",
  "hands.binarypb",
  "hands_solution_packed_assets.data",
  "hands_solution_simd_wasm_bin.wasm",
  "hands_solution_wasm_bin.wasm",
  "hand_landmark_lite.tflite",
  "hand_landmark_full.tflite"
)

$cdnHands = "https://cdn.jsdelivr.net/npm/@mediapipe/hands@0.4.1675469240"
$cdnDraw = "https://cdn.jsdelivr.net/npm/@mediapipe/drawing_utils@0.3.1675466124"

foreach ($f in $handsFiles) {
  $url = "$cdnHands/$f"
  $out = Join-Path $hands $f
  Write-Host "GET $f ..."
  Invoke-WebRequest -Uri $url -OutFile $out -UseBasicParsing
  Write-Host "  -> $((Get-Item $out).Length) bytes"
}

Write-Host "GET drawing_utils.js ..."
Invoke-WebRequest -Uri "$cdnDraw/drawing_utils.js" -OutFile (Join-Path $draw "drawing_utils.js") -UseBasicParsing
Write-Host "Done. Vendor assets are under Assets/HandTracking/vendor/"
