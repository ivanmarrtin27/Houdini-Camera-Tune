# Hand tracking — pipeline & calidad

## Stack actual (calidad prioritaria)

**MediaPipe Hands clásico vía WebView2** (`@mediapipe/hands` WASM + drawing utils), embebido en el stage de cámara.

- Cámara + overlay skeleton se renderizan **dentro** del WebView (misma calidad que el demo oficial de Hands).
- Landmarks (21) se envían a WPF por `WebMessage` → `HandLandmarkEngine` → openness → `OpennessBus` (audio / medidor / calibración).
- **No** requiere MSVC / C++ Build Tools.
- Depende del **WebView2 Evergreen Runtime** (ya viene en casi todo Windows 10/11).

Host local: `Assets/HandTracking/` (`index.html` + `bridge.js` + `vendor/`), servido con `SetVirtualHostNameToFolderMapping` → `https://cameratune.hands/`.

### Assets locales (Fase 6 — portable / offline)

Los binarios WASM/data **y** los modelos landmark `.tflite` de Hands están **vendored** en:

```
Assets/HandTracking/vendor/hands/           @mediapipe/hands@0.4.1675469240
  (incl. hand_landmark_lite.tflite + hand_landmark_full.tflite — obligatorios en initialize)
Assets/HandTracking/vendor/drawing_utils/   @mediapipe/drawing_utils@0.3.1675466124
```

Se copian al output / publish junto al exe (`Content` → `CopyToOutputDirectory`). En runtime, `bridge.js` resuelve URLs absolutas bajo `https://cameratune.hands/` y usa `vendor/hands/` primero; solo cae a jsDelivr CDN si el vendor está incompleto o falla.

Re-descargar (máquina de desarrollo con red):

```powershell
.\scripts\vendor-hands.ps1
```

### Por qué se abandonó OpenCV Zoo ONNX como primario

El pipeline palm 192² + pose 224² (Zoo) **no llega** a la calidad del demo MediaPipe Hands: landmarks inestables, ROI que se despega al mover la mano, foreshortening flojo. Las mejoras de ROI tracking / EMA / umbrales ayudaron, pero el techo es el modelo convertido, no el cableado. Con calidad como prioridad, el path correcto es el runtime oficial de Hands (JS/WASM).

Zoo ONNX sigue en el repo (`Assets/Models/`, clases `PalmDetector` / `HandPoseEstimator`) como legado, **no** se usa en el stage.

| Antes (Zoo ONNX) | Ahora (WebView2 Hands) |
| --- | --- |
| Palm SSD + pose crop | Tracking nativo MediaPipe Hands (`modelComplexity: 1`) |
| Overlay WPF aproximado | Overlay `drawConnectors` / `drawLandmarks` (demo) |
| Cámara OpenCvSharp | `getUserMedia` en WebView2 |
| Calidad insuficiente | Cerca del demo Hands |

Openness sigue en `[0,1]`, sin mano → `0`, calibración + audio intactos. Tras el cambio de backend, **recalibra** una vez (puño → palma abierta).

## Dependencias extra

| Dep | Notas |
| --- | --- |
| **WebView2 Runtime** | Evergreen; Win10/11 suele traerlo. Si falta: [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) |
| **Vendor Hands** | Incluido en publish; sin red en el PC destino |
| NuGet | `Microsoft.Web.WebView2` |

Sin Python sidecar. Sin VS C++ Build Tools.

## Cómo probar

1. `dotnet build` / `dotnet run --project src/CameraTune`
2. Permite cámara si Windows lo pide.
3. Primera carga puede tardar unos segundos (“Loading MediaPipe Hands…”).
4. Mano a ~40–80 cm, luz frontal: skeleton debe **pegarse** al mover (calidad demo).
5. Abrir/cerrar → medidor Intensidad; sin mano → 0.
6. Preview espejado por defecto (`selfieMode: true`).
7. **Calibrar** en el panel tras el primer uso con este backend.

## Alternativas (no usadas)

| Opción | Veredicto |
| --- | --- |
| Python + `mediapipe` pip + IPC | Calidad igual de buena; más peso (runtime Python). Solo si WebView2 fallara. |
| MediaPipe Tasks C++ nativo | Suele pedir MSVC — descartado. |
| Seguir afinando Zoo ONNX | No alcanza calidad demo. |
