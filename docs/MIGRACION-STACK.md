# Camera Tune — Historial de migración de stack

| Campo | Valor |
| --- | --- |
| Última actualización | 2026-12-05 |
| Spec actual | **v1.2** ([`SPEC.md`](SPEC.md)) |
| Stack vigente | **.NET 8 + WPF + NAudio (WASAPI) + OpenCvSharp/ONNX** |

Las decisiones de **producto** (layout, mano→intensidad, calibración, 6 presets, Record placeholder, dark+verde, ES/EN, Windows first, una mano en v1) **no cambian** entre migraciones. Solo cambia la tecnología de ejecución.

---

## Línea de tiempo

```
Tauri 2 + Rust + WASAPI     →    Electron + Web Audio     →    C# + NAudio + WPF
(requiere MSVC)                  (sin MSVC; latencia web)      (sin C++ Build Tools;
 spec v1.0                        spec v1.1                     .NET SDK sí; latencia WASAPI)
                                                                spec v1.2  ← vigente
```

---

## 1) Tauri → Electron (2026-12-05, spec 1.0 → 1.1)

| Campo | Valor |
| --- | --- |
| De | Tauri 2 + Rust + WASAPI nativo + pitch nativo |
| A | Electron + Vite + React + getUserMedia + MediaPipe WASM + Web Audio / AudioWorklet |

### Por qué
El path Tauri/Rust en Windows **exige Visual Studio Build Tools (MSVC)**. El usuario rechazó esa dependencia. Se aceptó un stack **100 % web/JS empaquetado**, sabiendo el tradeoff de latencia frente a WASAPI nativo.

### Tradeoffs de ese paso

| Tema | Tauri (plan) | Electron (1.1) |
| --- | --- | --- |
| Latencia mic→monitor | ≤ 40 ms (aceptable ≤ 60 ms) | Objetivo ≤ 80–120 ms (demo ≤ 150 ms) |
| Toolchain | Rust + MSVC | Node + npm |
| Audio | Hilo nativo | AudioWorklet |

---

## 2) Electron → C# + NAudio (2026-12-05, spec 1.1 → 1.2) — **vigente**

| Campo | Valor |
| --- | --- |
| De | Electron + Vite + React + Web Audio / AudioWorklet |
| A | **.NET 8 + WPF + NAudio WASAPI + OpenCvSharp + ONNX Hand Landmarker + DSP NuGet** |

### Por qué
El usuario priorizó **sonido profesional + fluidez** por encima del techo del Web Audio. Rechazó seguir con Electron/Tauri como path. Aceptó **C#**: requiere **.NET 8 SDK**, **no** el workload Visual Studio **C++** Build Tools (los nativos llegan por NuGet prebuilt).

### Qué se gana
- WASAPI real vía **NAudio** (Shared default / Exclusive opcional) → latencia objetivo **~30–80 ms**.
- UI de escritorio madura (**WPF**) con animaciones y tema dark sencillos en Cursor.
- Publish **self-contained** win-x64: copiar carpeta a otro PC sin instalar runtime.
- Visión sin MSVC: **OpenCvSharp** + **OnnxRuntime** (plan B: WebView2 solo-visión).

### Qué se pierde / tradeoffs

| Tema | Electron (1.1) | C# + NAudio (1.2 vigente) |
| --- | --- | --- |
| Latencia mic→monitor | ~80–150 ms (web) | Objetivo **~30–80 ms** (WASAPI) |
| Toolchain desarrollo | Node + npm | **.NET 8 SDK** (+ extensión C# en Cursor) |
| UI | React + Chromium | **WPF** (WinUI 3 = alt) |
| DSP | AudioWorklet JS/WASM | SoundTouch.NET / NWaves (+ spike calidad) |
| Peso | Chromium embebido | Runtime .NET self-contained (sin Chromium salvo plan B) |
| C++ Build Tools | No | **No** (igual que Electron; distinto de Tauri) |

**Caveat honesto:** NAudio + NuGet pitch no es Antares. Shared es estable; Exclusive puede bajar más el floor. Spike de calidad DSP obligatorio antes de fijar la lib.

### Qué queda igual (producto)
- Una ventana: panel colapsable + cámara.
- Openness de palma → intensidad; sin mano → 0; wizard de calibración.
- 6 presets + editor dedicado; Record placeholder.
- Dark + verde; i18n ES/EN; Windows first; una mano v1.

---

## Futuro opcional (no v1)

- Compilar nativos propios (MediaPipe C++, DSP C++) solo si el usuario **acepta** MSVC más adelante.
- WinUI 3 como reemplazo de WPF si se prioriza look Fluent Windows 11.
- Virtual cable / OBS, MIDI out → v2 (SPEC §11).

---

## Docs actualizados en la migración vigente (→ C# + NAudio)

- [`SPEC.md`](SPEC.md) — v1.2: arquitectura, stack, NF latencia ~30–80 ms, riesgos, decisiones.
- [`FASES.md`](FASES.md) — fases 0–6 WPF/.NET → publish; spikes WASAPI / ONNX / pitch NuGet.
- [`SETUP-CURSOR.md`](SETUP-CURSOR.md) — .NET 8 SDK + C# extension; MSVC C++ **no**; Electron/Tauri fuera del path.
- [`../README.md`](../README.md) — blurb de stack.

**Sin scaffold de aplicación aún** — solo documentación.
