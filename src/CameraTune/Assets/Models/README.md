# Hand tracking models (LEGACY — not primary)

OpenCV Zoo ONNX palm+pose models. **No longer used** by the camera stage.

Primary tracking is **WebView2 + MediaPipe Hands WASM** — see [`docs/HAND-TRACKING.md`](../../../../docs/HAND-TRACKING.md) and `Assets/HandTracking/`.

| File | Role | Input |
| --- | --- | --- |
| `palm_detection_mediapipe_2023feb.onnx` | Palm / hand detector | RGB NHWC `[1,192,192,3]` float `/255` |
| `handpose_estimation_mediapipe_2023feb.onnx` | 21 landmarks + handedness | RGB NHWC `[1,224,224,3]` float `/255` |

**Source:** [opencv/opencv_zoo](https://huggingface.co/opencv/opencv_zoo) — MediaPipe Hands converted to ONNX (Apache-2.0).

Kept in-repo only as a possible offline fallback experiment; the app does not load them on the main path.
