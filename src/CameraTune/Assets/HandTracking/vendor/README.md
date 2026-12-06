# MediaPipe Hands (vendored)

Pinned copies of `@mediapipe/hands@0.4.1675469240` and `@mediapipe/drawing_utils@0.3.1675466124` so published builds work **offline** (no CDN required at runtime).

Must include WASM/JS **and** landmark models (`hand_landmark_lite.tflite`, `hand_landmark_full.tflite`). Hands loads those via `locateFile` at `initialize()` — they are not inside `hands_solution_packed_assets.data`.

Re-download / refresh from the repo root:

```powershell
.\scripts\vendor-hands.ps1
```

Do not edit WASM/data binaries by hand. Source: [jsDelivr](https://www.jsdelivr.com/package/npm/@mediapipe/hands).
