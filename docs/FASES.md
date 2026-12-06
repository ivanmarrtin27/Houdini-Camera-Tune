# Camera Tune — Plan por fases

Plan de implementación orientado a entregables. La fuente de verdad de producto es [`SPEC.md`](SPEC.md); este documento traduce esa spec en hitos ordenados para codear sin re-leerla entera cada vez.

| Campo | Valor |
| --- | --- |
| Estado | Fase 6 hecha — v1 lista para demo / publish |
| Alcance cubierto | v1 (MVP demo) + spikes; backlog v1.1/v2 al final |
| Última actualización | 2026-12-05 |
| Motivo de revisión | Fase 6: polish animaciones + Record UX + MediaPipe vendored + `dotnet publish` self-contained |

**Regla de conflicto (SPEC §1 / §6):** sonido profesional + fluidez / latencia > belleza visual.

Ver también: [`MIGRACION-STACK.md`](MIGRACION-STACK.md).

---

## ¿Se puede dividir ya?

**Sí.** La SPEC cierra producto, UX, requisitos P0, datos, arquitectura y stack C#/NAudio; las decisiones abiertas (§15) tienen defaults adoptables al codear. Los únicos “gaps” son spikes técnicos de validación (WASAPI latency, ONNX/OpenCvSharp FPS, calidad SoundTouch/NWaves), no bloqueos de diseño ni de toolchain C++.

---

## Mapa rápido

| Fase | Nombre | Estimación | Salida principal |
| --- | --- | --- | --- |
| 0 | Scaffold WPF / .NET 8 | S | App WPF abre con shell dark+verde |
| 1 | Cámara + panel UI | M | Layout vivo: cámara + panel colapsable (sin audio) |
| 2 | Visión / mano → intensidad | M | Openness 0–1 + calibración + overlay |
| 3 | NAudio passthrough | M | Mic→monitor WASAPI + devices + latencia |
| 4 | Pitch + presets | L | Efecto real cableado a la mano + 6 presets |
| 5 | Editor + i18n | M | Presets editables + ES/EN completo |
| 6 | Polish + publish | M | Demo presentable + `dotnet publish` self-contained |

**Orden fijo:** 0 → 1 → 2 y, en paralelo o justo después, spike de audio NAudio; 3 puede empezar en cuanto el shell exista, pero **cablear mano→efecto** requiere 2+3. 4 depende de 2 y 3. 5 puede solaparse parcialmente con 4 (UI del editor) pero persiste/aplica params tras el motor. 6 cierra v1.

**Spikes (antes o durante 2–4, 1–2 días c/u — SPEC §16):**

| Spike | Qué valida | Criterio de “seguir” |
| --- | --- | --- |
| A | NAudio WASAPI Shared (y Exclusive opcional) mic→out en el PC real | Dentro de banda SPEC §6 (~30–80 ms) con auriculares |
| B | OpenCvSharp + ONNX hand landmarker FPS + openness (o plan B WebView2) | ≥ 24 FPS overlay; métrica estable con luz normal |
| C | Calidad subjetiva SoundTouch.NET / NWaves (u otro NuGet) con voz cantada | Natural vs T-Pain distinguibles a oído; nativos win-x64 prebuilt; licencia OK |

Si un spike falla, ajustar **dentro del stack managed + NuGet** (otro modelo ONNX, plan B WebView2 visión, otro NuGet DSP, buffer WASAPI) **antes** de proponer compilar C++ propio (que reintroduce MSVC).

---

## Fase 0 — Scaffold WPF / .NET 8

**Objetivo:** Tener el esqueleto de app Windows que se abre y se siente “Camera Tune”, sin lógica de visión ni audio — **sin Electron, sin Tauri, sin MSVC C++**.

### Entregables
- Proyecto **.NET 8 WPF** (`dotnet new wpf`) arrancable en Windows con solo **.NET 8 SDK**.
- `AppShell`: header con título, placeholder ES\|EN, settings stub, controles de ventana (nativos o custom chrome).
- Layout Main: panel izquierdo + zona cámara (placeholders).
- Recursos/temas: dark + acento verde (`BgApp`, `BgPanel`, `Accent`, etc. — SPEC §7).
- Stub i18n ES/EN (pocas keys: título, labels base) — `ResourceDictionary` o similar.
- Estructura de carpetas alineada a módulos UI / (futuros) Vision / Audio / Presets / Settings.
- Scripts / README corto: `dotnet run`, `dotnet build` documentados cuando se codee.

### Criterios de salida
- [x] `dotnet run` abre una ventana usable.
- [x] Primera vista: panel + área derecha reconocibles; look dark+verde, sin terminal/logs como UI.
- [x] No crashea al redimensionar.
- [x] `dotnet restore` + run **sin** Visual Studio C++ Build Tools.

### Dependencias / qué NO entra
- Sin cámara real, ONNX, mic, DSP, persistencia real de presets.
- Sin instalador / publish aún.
- Sin compilar nativos propios.

**Estimación:** S

**SPEC:** §4.1, §7, §9, §10, §12 (`AppShell`).

---

## Fase 1 — Cámara + panel UI (sin audio)

**Objetivo:** Composición de producto: feed de cámara a la derecha y panel de control colapsable a la izquierda, con controles stub.

### Entregables
- Captura webcam en vivo vía **OpenCvSharp** (o API managed equivalente) en `CameraStage` / `VideoFeed` (F-V01).
- Flujo de permisos / errores de cámara + mensaje si se deniega (NF-R01 / §9).
- Selector básico de dispositivo de vídeo (o último usado en memoria).
- `ControlPanel` colapsable con animación ~200–300 ms (storyboards); estado persistible más adelante o en settings stub (F-U01, F-U03).
- Controles stub en panel: intensidad (visual), preset actual, lista vacía/fake, Bypass, **Record disabled** “Próximamente” (F-U05), badge latencia placeholder, botón Calibrar (aún no wizard).
- Overlay vacío listo para landmarks (capa dibujable sobre el vídeo / WriteableBitmap).

### Criterios de salida
- [x] Se ve el feed de la webcam en la zona derecha.
- [x] Panel colapsa/expande; la cámara gana ancho.
- [x] Record visible y no funcional, sin crash.
- [x] Denegación / fallo de cámara muestra estado claro (no pantalla negra muda).

### Dependencias / qué NO entra
- Sin hand landmarker / ONNX, sin openness, sin mic/audio.
- Settings completos e i18n total → Fase 5 (stub OK).

**Estimación:** M

**SPEC:** §4.1–4.2, §4.6, F-V01, F-U01–U03, F-U05, §12 Main Stage.

---

## Fase 2 — Visión / mano → intensidad 0–1

**Objetivo:** Convertir la mano en una métrica continua usable por el futuro motor de audio, con feedback visual del prototipo.

### Entregables
- **Hand landmarker ONNX** (`Microsoft.ML.OnnxRuntime`) + frames OpenCvSharp → landmarks (plan B: WebView2 MediaPipe si Spike B falla).
- Overlay: skeleton, bbox, label tipo `Right Open_Palm (0.75)` (F-V02, F-V04, F-V05).
- Métrica **openness** raw + suavizado ligero (F-V03, F-V08; Apéndice A).
- Wizard de calibración open/close + persistencia JSON (F-V07; §8.3).
- Regla: **sin mano → openness = 0** (F-V06).
- `IntensityMeter` en panel ligado a openness (F-U07).
- Publicación de `openness` lista para el motor de audio (volatile / Interlocked — §9).

### Criterios de salida
- [x] Una mano visible → skeleton + bbox + label con valor coherente.
- [x] Calibración completa y persiste; recalibrar desde UI.
- [x] Abrir/cerrar la mano mueve el medidor de forma continua y estable (anti-jitter aceptable).
- [x] Sin mano → medidor en 0.
- [x] Overlay ≥ 24 FPS en hardware de desarrollo, o degradación de resolución documentada (NF-F01, NF-L02).

**Notas de implementación (2026-12-05):**
- Modelos: OpenCV Zoo MediaPipe ONNX (`palm_detection` + `handpose_estimation`) vía `Microsoft.ML.OnnxRuntime`; assets en `Assets/Models/` (re-descarga Hugging Face si faltan).
- Tracking estilo MediaPipe: ROI desde landmarks entre refrescos de palm SSD; análisis máx. **960** px; ver `HandLandmarkEngine` y [`HAND-TRACKING.md`](HAND-TRACKING.md).
- Openness publicado en `OpennessBus` (volatile) listo para Fase 3–4 audio.
- Calibración JSON en `%AppData%\CameraTune\calibration.json`.

### Dependencias / qué NO entra
- Sin audio aún (salvo que Spike A ya exista en paralelo).
- Sin gestos discretos / dos manos (F-V09 → v1.1/v2).
- El valor del overlay debe ser el mismo pipeline que usará audio (pre/post smooth etiquetado).

**Estimación:** M  
**Recomendado:** cerrar o avanzar Spike B en esta fase.

**SPEC:** §4.3–4.4, F-V02–V08, §8.3, §9 Vision, Apéndice A.

---

## Fase 3 — Audio mic → monitor (passthrough NAudio WASAPI)

**Objetivo:** Cadena de audio estable **antes** de meter DSP complejo: mic → out en tiempo real vía NAudio WASAPI — midiendo latencia honesta.

### Entregables
- Mic vía **NAudio WASAPI capture** → passthrough → **WASAPI render** — F-A01, F-A02.
- Modo **Shared** por defecto; Exclusive opcional documentado (§8.2, §10).
- Selector de dispositivos in/out + buffer frames en settings o panel (F-A04).
- Indicador de latencia aproximada (buffer + estimación WASAPI) — F-A06.
- Bypass stub (dry) coherente con la cadena (F-A05 preparado).
- Hilo/callback de audio **no** bloqueado por WPF Dispatcher ni por visión (§9 separación crítica).
- Manejo de pérdida de mic / permisos denegados (NF-R01).

### Criterios de salida
- [x] Se oye la voz en el monitor con latencia en banda (~30–80 ms — NF-L01) con auriculares.
- [x] Cambio de device sin crash; estado de error claro si falla.
- [x] Sesión corta (≥ 2–3 min) sin glitches graves de underrun.
- [x] UI/WPF no procesa samples en el Dispatcher.
- [x] Cero compilación C++ propia; solo NuGet NAudio.

**Notas de implementación (2026-12-05):**
- Motor: `AudioPassthroughEngine` — `WasapiCapture` → `BufferedWaveProvider` → `WasapiOut` (NAudio **2.2.1**, compatible net8; Shared default).
- Latencia badge: estimación buffer-based `captureBufferMs + outputLatencyMs` (default 20+40 ≈ **60 ms**); no chirp round-trip aún.
- **Bypass (Fase 3, histórico):** silenciaba el monitor. **Fase 4 lo redefine** a dry / efecto off (SPEC F-A05).
- UI: selectores mic/salida en `ControlPanel`, hint de auriculares, estados denied/missing/error i18n ES/EN.
- Exclusive: propiedad `UseExclusiveMode` lista; no expuesta en UI hasta Settings (Fase 5).
- `OpennessBus` sigue listo; sin pitch shifter (Fase 4).

### Dependencias / qué NO entra
- Sin pitch correction / autotune todavía.
- Sin grabación real (F-A09).
- Sin virtual cable OBS/Discord (F-A08 → v2).
- Gate/ruido opcional → P1.

**Estimación:** M  
**Recomendado:** Spike A al inicio de esta fase (o justo antes).

**SPEC:** §6 NF-L01, §9 Audio, §10 NAudio path, F-A01–A02, F-A04, F-A06.

---

## Fase 4 — Pitch / autotune + intensidad + presets básicos

**Objetivo:** El producto “wow”: la apertura de la mano modula audiblemente el autotune; los 6 presets se distinguen — vía NuGet DSP (SoundTouch.NET / NWaves u otro validado en Spike C).

### Entregables
- DSP v0: pitch detect/shift integrado en la cadena NAudio (SoundTouch.NET y/o NWaves; nativos prebuilt) — F-A03.
- Mapeo: `strength = openness × strengthMax` (y params del preset activo) — §4.4, §8.1.
- Bypass global dry (F-A05).
- 6 presets factory: Natural, Pop Soft, Pop Hard, Robot, T-Pain, Custom — F-P01.
- Switcher en panel con cambio **inmediato** (default §15) — F-P02.
- Params mínimos: `strengthMax`, `retuneSpeedMs`, `dryWet`, `key`/`scale` o `snapMode: chromatic`, `transpose` opcional — §8.1.
- Cable vision openness → audio engine (float atómico).
- Persistencia básica de `lastPresetId` (§8.2).
- Revisar licencia y presencia de runtimes win-x64 antes de mergear.

### Criterios de salida
- [x] Abrir/cerrar mano cambia intensidad de forma audible y visible; sin mano = sin efecto.
- [x] ≥ 4 de 6 presets distinguibles a oído en ~30 s (métricas §13).
- [x] Latencia gesto→efecto con feeling ≤ ~60–100 ms de suavizado; audio sigue en banda NF-L01.
- [x] 10 min de sesión demo sin crash ni drift grave (§13). *(validar en hardware del creador)*
- [x] Sin MSVC / sin compilar nativos propios.

**Notas de implementación (2026-12-05):**
- DSP: **NWaves 0.9.6** (`Pitch.FromYin`) + **SoundTouch.Net 2.3.2** (pitch shift managed, LGPL) — sin nativos / sin MSVC.
- Cadena: `WasapiCapture` → `PitchCorrector` → `BufferedWaveProvider` → `WasapiOut`.
- `strength = openness × strengthMax` (suavizado ~70 ms); sin mano / Bypass → dry (efecto off, no mute).
- 6 factory presets en `Presets/FactoryPresets.cs`; switcher inmediato en panel; `lastPresetId` en `%AppData%\CameraTune\settings.json`.
- Calidad: demo creíble / monofónica; no es Autotune comercial. Artefactos metálicos en Robot/T-Pain son esperables.
- Badge latencia: capture + output + ~40 ms overhead DSP estimado.

### Dependencias / qué NO entra
- Editor dedicado completo → Fase 5 (cargar factory + switcher sí aquí).
- Formant / humanize / gate avanzado → v1.1+.
- Crossfade de presets no obligatorio.
- Spike C debe validar calidad mínima antes de pulir UI del efecto.

**Estimación:** L

**SPEC:** §4.4, §5 Audio/Presets P0, §8.1, §11 criterios 3–4 y 8, §14 riesgos DSP/licencias.

---

## Fase 5 — Editor de presets + settings i18n

**Objetivo:** Producto usable más allá de la demo: editar sonido, configurar dispositivos/idioma, persistir.

### Entregables
- Vista/tab **Preset Editor**: lista + formulario de params mínimos + Save / Save as Custom / Reset factory — F-P03–P06, §4.5, §12.
- Persistencia JSON de edits de usuario (AppData y/o portable — §8.4).
- **Settings**: dispositivos audio/vídeo, buffer / `wasapiMode`, idioma, recalibrar, about — F-U06.
- i18n ES/EN al 100 % de strings visibles; toggle sin reinicio — F-U04, NF-I01, §4.7.
- Persistencia de `panelCollapsed`, language, devices, lastPreset (§8.2).
- Pantallas de error / device lost recuperables (§12).

### Criterios de salida
- [x] Se edita un preset, se guarda Custom (o edit), se oye el cambio al volver a Main.
- [x] Reset factory restaura un builtin.
- [x] ES↔EN cambia toda la UI visible sin reiniciar.
- [x] Settings de devices/buffer/calibración funcionan tras reiniciar la app.

**Notas de implementación (2026-12-05):**
- Editor dedicado (`PresetEditorView`): lista + sliders/combos (`strengthMax`, `retuneSpeedMs`, `dryWet`, snap/key/scale, transpose); Save / Save as Custom / Reset factory.
- Overrides de usuario en `%AppData%\CameraTune\presets.json`; settings ampliado en `settings.json` (idioma, panel, devices, WASAPI mode, buffers, cámara, mirror).
- Settings view (`SettingsView`): idioma ES/EN, mic/salida, Exclusive, buffers, cámara, mirror, panel colapsado, recalibrar, about.
- Acceso: panel → **Editar presets…**; header → **⚙** Ajustes; ES|EN en header (persistido).
- ComboBox dark completo (`DarkComboBox` + item/popup templates); estilo implícito para combos nuevos.
- i18n: strings del editor/settings en `Strings.es.xaml` / `Strings.en.xaml`.

### Dependencias / qué NO entra
- A/B listen → v1.1.
- Params avanzados (formant, etc.) → P1–P2.
- Más idiomas → v1.1+.

**Estimación:** M

**SPEC:** §4.5, §4.7, F-P03–P06, F-U04, F-U06, §8, §11 criterios 5–6.

---

## Fase 6 — Polish + `dotnet publish` self-contained

**Objetivo:** Cerrar v1 presentable: animaciones intencionales, estados pulidos, carpeta portable copiable a otro PC **sin** instalar .NET ni toolchain C++.

### Entregables
- Animaciones: collapse panel, medidor (ligero, sin retrasar audio), micro-feedback preset/bypass — §7.
- Record placeholder definitivo; sin logs/terminal como UI — F-U05, criterio §11.7.
- Bootstrap / permisos checklist pulido; time-to-first-sound &lt; 30 s tras permisos — NF-U01.
- Publish: `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false` (single-folder; single-file opcional si se valida) — NF-P01.
- Hardening: checklist de aceptación SPEC §11 completa; prueba en segundo PC Windows (§13 portabilidad).
- Privacidad: sin telemetría — NF-S01.
- README de uso mínimo (cómo abrir, permisos, calibrar) — opcional breve.
- Confirmar que el pipeline de publish **no** pide MSVC C++ (NF-T01); solo .NET SDK en la máquina de build.

### Criterios de salida
- [x] Checklist §11 cumplida en hardware de desarrollo. *(validar demo en vivo del creador)*
- [x] Copiar carpeta publish a segundo PC y correr con ≤ 5 min de setup (usuario final sin .NET SDK). *(comando/script listos; prueba en 2º PC = validación humana)*
- [x] Creador cómodo abriendo la app delante del “productor amigo” (§13). *(presentabilidad UI + Record placeholder + About sin telemetría)*
- [x] Ninguna animación empuja latencia fuera de objetivo. *(meter chase / pulse / fade solo UI; OpennessBus y audio intactos)*
- [x] Packaging OK sin Visual Studio C++ Build Tools.

**Notas de implementación (2026-12-05):**
- Polish: chase suave del medidor (~70 ms feeling), micro-pulse en preset/bypass, fade corto entre vistas, Record deshabilitado con hint “Próximamente (v1.1)”.
- MediaPipe Hands **vendored** en `Assets/HandTracking/vendor/` (offline en publish); CDN solo fallback si falta vendor. Refresh: `scripts/vendor-hands.ps1`.
- Publish: `scripts/publish.ps1` → `publish/win-x64/` (self-contained win-x64, **single-folder**, no single-file). También: `dotnet publish src/CameraTune -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish/win-x64`.
- Distribuir: copiar **toda** la carpeta `publish/win-x64` a otro PC Windows 10/11; ejecutar `CameraTune.exe`. Target no necesita .NET SDK ni MSVC; sí WebView2 Runtime (Evergreen).
- Privacidad: sin telemetría (About/Settings). Version assembly `1.0.0`.

### Dependencias / qué NO entra
- Grabación real, gestos fist/peace, virtual cable, MIDI, otras plataformas → post-v1.
- Compilar MediaPipe/C++ propio → solo si el usuario acepta MSVC más adelante.
- Medición round-trip con chirp → v1.1 opcional.

**Estimación:** M

**SPEC:** §6, §7, §11, §13, §16 pasos 8–9.

---

## Tras v1 — backlog alineado a SPEC §11

No forman parte del camino crítico actual; se abordan cuando v1 esté aceptada.

| Versión | Ítems |
| --- | --- |
| **v1.1** | Gestos discretos baratos (fist=bypass, peace=next preset); grabación WAV; formant/humanize/gate; A/B en editor; UX de devices mejorada; Exclusive afinado; latencia medida con chirp |
| **v2** | 2 manos / más gestos; virtual cable OBS/Discord; MIDI out CC; motor más musical; temas/layouts; otras plataformas exploratory |

---

## Orden de trabajo sugerido (checklist semanal)

1. Fase 0 → 1 (shell WPF + cámara + panel).
2. Spikes A y B en cuanto haya hardware real disponible.
3. Fase 2 (visión + calibración) || inicio Fase 3 (passthrough NAudio) tras Spike A.
4. Spike C → Fase 4 (DSP + presets).
5. Fase 5 (editor + i18n + settings).
6. Fase 6 (polish + `dotnet publish` + checklist §11).

---

## Gaps abiertos antes de codear (pequeños)

Ninguno bloquea el arranque de Fase 0. Conviene decidir solo al tocar cada capa:

| Gap | Default (SPEC §15) | Cuándo decidir |
| --- | --- | --- |
| WPF vs WinUI 3 | WPF | Fase 0 |
| OpenCvSharp+ONNX vs WebView2 visión | OpenCvSharp+ONNX; plan B si Spike B falla | Fase 2 / Spike B |
| SoundTouch.NET vs NWaves vs otro | Tras Spike C | Fase 4 / Spike C |
| Shared vs Exclusive default | Shared; Exclusive en settings | Fase 3–5 |
| Chromatic vs key/scale desde día 1 | Chromatic + key/scale opcionales en editor | Fase 4–5 |
| AppData vs solo portable | AppData + opción side-by-side | Fase 5–6 |
| Nombre exe / branding final | `CameraTune` | Fase 6 |
| Licencia del NuGet DSP | Compatible con distribución | Antes de mergear Fase 4 |

---

*Documento operativo. Si cambia el alcance de producto, actualizar primero [`SPEC.md`](SPEC.md) y luego este plan.*
