# Camera Tune — Especificación de producto y técnica

| Campo | Valor |
| --- | --- |
| Versión del documento | 1.2 |
| Estado | Base acordada (listo para implementación) |
| Idioma del documento | Español |
| Plataforma objetivo v1 | Windows 10/11 (64-bit) |
| Última actualización | 2026-12-05 |
| Motivo de revisión | Cambio de stack: Electron/web → **C# + NAudio + WPF** (.NET 8; sin Visual Studio C++ Build Tools) |

---

## 1. Resumen ejecutivo

**Camera Tune** es una aplicación de escritorio de una sola ventana donde la **apertura de la mano** detectada por webcam controla en tiempo real la **intensidad de autotune** aplicada a la voz del micrófono.

La UI combina un **panel de control profesional oscuro** (izquierda, colapsable) con un **feed de cámara en vivo** con overlay de tracking (derecha). El usuario calibrá la mano al inicio, elige un preset y canta; al abrir/cerrar la mano, el efecto responde de forma continua. La latencia se optimiza con **NAudio WASAPI** y un hilo de audio dedicado; el objetivo honesto de v1 es **~30–80 ms** mic→monitor (más ambicioso que el path Electron/Web Audio).

**One-liner:** App de escritorio Windows (.NET/WPF) donde gestos de mano por webcam controlan el autotune del micrófono en tiempo real, con presets y UI oscura profesional.

**Prioridad absoluta cuando hay conflicto:** **sonido profesional + fluidez / latencia** > belleza visual (ver §6 y §10).

---

## 2. Problema / propuesta de valor

### Problema
Los efectos de autotune en vivo suelen controlarse con knobs, MIDI o ratón. Eso rompe el flow en improvisación, streams o demos rápidas. Las demos de hand-tracking existen, pero rara vez se conectan a un motor de pitch-correction usable y con UI de producto.

### Propuesta
Unir **visión (mano → métrica 0–1)** con **audio en tiempo real (mic → pitch correction → monitor)** en una app portable, con presets editables y look profesional, para que el creador pueda demostrar y usar el efecto sin DAW — con audio nativo Windows (**WASAPI vía NAudio**) y **sin exigir Visual Studio C++ Build Tools** (solo .NET 8 SDK + NuGets con nativos precompilados).

### Valor inmediato
- Control expresivo continuo (no solo on/off).
- Feedback visual inmediato (skeleton + etiqueta de gesto).
- Presets con identidad sonora clara (Natural → T-Pain).
- Empaquetado easy: `dotnet publish` self-contained win-x64 (copiar carpeta a otro PC Windows).
- Prioridad a latencia y calidad de audio por encima del stack web anterior.

---

## 3. Usuarios y contexto

| Usuario | Rol | Necesidad |
| --- | --- | --- |
| **Creador (usuario primario v1)** | Desarrolla y usa la app | Demo estable, control intuitivo, latencia baja, UI presentable, setup con .NET SDK (sin MSVC C++) |
| **Productor amigo (secundario)** | Espectador / tester ocasional | Entender la app en <2 minutos, oír diferencia entre presets, no pelearse con instalación |

### Contexto de uso
- Escritorio Windows, webcam + micrófono.
- Sesión corta de prueba / improvisación / demo cara a cara.
- Un solo usuario a la vez; no multi-usuario ni cloud.

### Fuera de perfil v1
- Integración DAW (VST host), broadcast a Discord/OBS como dispositivo virtual (posible futuro), estudio profesional completo.
- Compilar nativos propios con MSVC / CMake (opcional solo si el usuario acepta Build Tools más adelante).

---

## 4. Experiencia de usuario

### 4.1 Layout principal (una ventana)

```
┌──────────────────────────────────────────────────────────────┐
│  Camera Tune                          [ES|EN]  [⚙]  [─ □ ×] │
├────────────────────┬─────────────────────────────────────────┤
│  PANEL IZQUIERDO   │  CÁMARA / VISIÓN                        │
│  (colapsable)      │  Feed webcam a pantalla completa        │
│                    │  Overlay: skeleton + bbox + etiqueta    │
│  • Intensidad      │  ej. "Right Open_Palm (0.75)"            │
│  • Preset actual   │                                         │
│  • Lista presets   │                                         │
│  • Bypass / mute   │                                         │
│  • Record (soon)   │                                         │
│  • Estado latencia │                                         │
│  • Calibrar        │                                         │
└────────────────────┴─────────────────────────────────────────┘
```

- **Izquierda:** panel de control animado, tema dark + acento verde.
- **Derecha:** cámara en vivo (referencia visual del screenshot de prototipo).
- El terminal / logs crudos del prototipo **no** forman parte del producto; se sustituyen por el panel.

### 4.2 Flujo: arranque

1. Abrir la app (portable self-contained o instalada).
2. Solicitar / verificar permisos de **cámara** y **micrófono** si faltan (Windows Privacidad).
3. Selección rápida de dispositivos (o reutilizar últimos guardados).
4. Si no hay calibración válida → **wizard de calibración**.
5. Entrar a la vista principal con preset por defecto (**Natural**) e intensidad 0 hasta detectar mano.

### 4.3 Flujo: calibración

Wizard modal o pantalla dedicada (primera ejecución y desde “Recalibrar”):

1. **Cerrar la mano** → capturar baseline “cerrado” (varios frames, mediana).
2. **Abrir la mano** → capturar baseline “abierto”.
3. Confirmar → guardar mapeo a rango `[0, 1]` con márgenes anti-ruido.
4. Opción “Omitir” solo si ya existe calibración previa (usa la anterior).

**Regla de producto:** sin mano detectada → intensidad forzada a **0**.

### 4.4 Flujo: uso en vivo

1. Usuario canta al micrófono.
2. Visión publica `openness ∈ [0,1]` (suavizado ligero).
3. Audio aplica intensidad de corrección = `openness × intensidad_máxima_del_preset` (o equivalente).
4. Monitor por auriculares/salida seleccionada.
5. Cambiar preset desde la lista del panel (crossfade corto o cambio inmediato; preferir cambio inmediato si reduce complejidad/latencia).

### 4.5 Flujo: editar preset

- Editor en **pestaña/vista dedicada** (no modal pequeño): lista a la izquierda, parámetros a la derecha, A/B listen opcional en v1.1.
- Editar → Guardar / Guardar como / Restaurar fábrica.
- Preset **Custom** es el slot de usuario libre; los factory pueden clonarse a Custom o a un preset editable.

### 4.6 Flujo: colapsar panel

- Botón o handle en el borde del panel.
- Animación corta (~200–300 ms); la cámara gana ancho.
- Estado colapsado/expandido persistido en settings.

### 4.7 Flujo: cambiar idioma

- Interruptor ES / EN en header o Settings.
- Cambio inmediato de strings de UI; no requiere reinicio.
- Persistido en settings.

---

## 5. Requisitos funcionales

Prioridad: **P0** = debe estar en v1 · **P1** = deseable pronto (v1.1) · **P2** = futuro (v2+).

### Captura y visión

| ID | Requisito | Prioridad |
| --- | --- | --- |
| F-V01 | Captura webcam en vivo en el panel derecho | P0 |
| F-V02 | Detección de **una mano** con landmarks / skeleton overlay | P0 |
| F-V03 | Métrica continua de **apertura de palma** → `[0, 1]` | P0 |
| F-V04 | Etiqueta visible: lado + gesto aproximado + valor (ej. openness) | P0 |
| F-V05 | Bounding box alrededor de la mano | P0 |
| F-V06 | Sin mano → openness = 0 (intensidad autotune = 0) | P0 |
| F-V07 | Wizard de calibración open/close | P0 |
| F-V08 | Suavizado temporal ligero de openness (anti-jitter) | P0 |
| F-V09 | Dos manos / gestos discretos (puño=bypass, peace=preset…) | P1–P2 |

### Audio

| ID | Requisito | Prioridad |
| --- | --- | --- |
| F-A01 | Entrada: **voz del usuario por micrófono** (no playback del sistema) | P0 |
| F-A02 | Salida: monitor en tiempo real del audio procesado | P0 |
| F-A03 | Pitch correction / autotune con intensidad modulada por openness | P0 |
| F-A04 | Selector de dispositivo de entrada y salida | P0 |
| F-A05 | Bypass global (efecto off, dry) | P0 |
| F-A06 | Indicador de latencia aproximada o buffer | P0 |
| F-A07 | Gate / ruido básico opcional | P1 |
| F-A08 | Dispositivo de audio virtual hacia OBS/Discord | P2 |
| F-A09 | Grabación real a archivo | P1–P2 |

### Presets

| ID | Requisito | Prioridad |
| --- | --- | --- |
| F-P01 | 6 presets built-in: **Natural, Pop Soft, Pop Hard, Robot, T-Pain, Custom** | P0 |
| F-P02 | Cambio de preset en vivo desde el panel | P0 |
| F-P03 | Editor de presets en vista/pestaña dedicada | P0 |
| F-P04 | Parámetros mínimos editables (ver §8) | P0 |
| F-P05 | Persistencia de edits de usuario | P0 |
| F-P06 | Restaurar valores de fábrica por preset | P0 |
| F-P07 | Parámetros avanzados (formant, humanize fino, etc.) | P1–P2 |

### UI / app

| ID | Requisito | Prioridad |
| --- | --- | --- |
| F-U01 | Ventana única: panel izq. + cámara der. | P0 |
| F-U02 | Tema dark + acento verde | P0 |
| F-U03 | Panel colapsable/expandible con animación | P0 |
| F-U04 | i18n ES/EN conmutable | P0 |
| F-U05 | Botón **Record** presente como placeholder (“Próximamente” / disabled) | P0 |
| F-U06 | Settings: dispositivos, idioma, calibración, tema accent opcional | P0 |
| F-U07 | Medidor visual de intensidad ligado a la mano | P0 |
| F-U08 | MIDI out | Fuera de alcance (nota en §15) |

---

## 6. Requisitos no funcionales

| ID | Área | Objetivo v1 |
| --- | --- | --- |
| NF-L01 | Latencia audio mic→monitor | **C# / NAudio WASAPI (v1):** objetivo honesto **~30–80 ms** total estable con auriculares; preferir Shared estable primero; Exclusive como opción documentada si baja más el floor. *Más ambicioso que Electron/Web Audio (~80–150 ms); no se promete ASIO / plugin de estudio.* |
| NF-L02 | Latencia gesto→efecto | Openness actualizada ≥ 30 Hz; suavizado ≤ ~60–100 ms de feeling. |
| NF-F01 | Visión FPS | ≥ 24 FPS en overlay; ideal 30. Degradar resolución de análisis antes que bloquear UI. |
| NF-C01 | CPU | App usable en portátil gaming / mid-range moderno sin thermal throttle constante (ONNX hand landmarker + DSP pitch). |
| NF-U01 | UX | Arranque a primer sonido &lt; 30 s tras permisos; calibración &lt; 60 s. |
| NF-P01 | Portabilidad | **`dotnet publish -c Release -r win-x64 --self-contained`** single-folder (o single-file si se valida); copiar carpeta a otro Windows sin instalar .NET ni toolchain C++. |
| NF-I01 | i18n | 100 % strings de UI visibles en ES y EN. |
| NF-R01 | Robustez | Pérdida de cámara/mic → estado claro + reintento; no crash silencioso. |
| NF-S01 | Privacidad | Sin telemetría en v1; audio/vídeo solo locales. |
| NF-T01 | Toolchain Windows | **No** requerir Visual Studio **C++** Build Tools / MSVC. **Sí** requerir **.NET 8 SDK**. Nativos vía NuGet prebuilt OK. |

**Regla de conflicto:** si una animación, blur o efecto visual empuja la latencia fuera de objetivo, se simplifica o se desactiva. Sonido y fluidez ganan.

**Caveat de latencia (comunicar al usuario):** WASAPI Shared suele situarse en la banda §6; Exclusive puede bajar más a costa de exclusividad del dispositivo. La calidad del pitch correction depende del spike de DSP (SoundTouch.NET / NWaves / alternativa). Usar auriculares. No se promete feeling Antares comercial en v1.

---

## 7. Diseño visual

### Dirección
- **Dark UI profesional** (fondos near-black / charcoal, no púrpura genérico AI).
- **Acento secundario verde** (ej. `#2EE59D` / `#22C55E` — definir brushes/recursos WPF).
- Tipografía clara, legible en panel denso; evitar stacks por defecto genéricos si se elige identidad; prioridad: legibilidad en controles de audio.
- Referencia de composición: panel de control a la izquierda (donde hoy hay terminal) + vídeo con tracking a la derecha (como el screenshot de prototipo).

### Tokens sugeridos (orientativos)

| Token | Uso |
| --- | --- |
| `BgApp` | Fondo ventana |
| `BgPanel` | Panel izquierdo |
| `Accent` | Verde: intensidad, CTA, foco |
| `TextPrimary` / `TextMuted` | Jerarquía |
| `Danger` | Errores / permisos denegados |
| `OverlayHand` | Colores skeleton (pueden mantenerse multi-color por dedo como en el prototipo) |

### Animaciones (intencionales, pocas)
1. Expand/collapse del panel (storyboards WPF).
2. Transición suave del medidor de intensidad (ligera; no retrasar el audio).
3. Micro-feedback al cambiar preset / bypass.

Evitar: glow excesivo, pills decorativas, cards innecesarias, clutter de stats.

### Overlay de cámara (mantener feeling del prototipo)
- Skeleton por landmarks coloreados.
- Bbox.
- Label tipo `Right Open_Palm (0.75)` — el número debe reflejar la métrica de openness usada por el audio.

---

## 8. Modelo de datos

### 8.1 Preset

```json
{
  "id": "pop-hard",
  "name": "Pop Hard",
  "builtin": true,
  "params": {
    "strengthMax": 0.95,
    "retuneSpeedMs": 20,
    "dryWet": 1.0,
    "key": "C",
    "scale": "major",
    "snapMode": "chromatic"
  }
}
```

#### Parámetros **mínimos v1** (necesarios para que los 6 presets se sientan distintos)

| Parámetro | Rol | Notas |
| --- | --- | --- |
| `strengthMax` | Techo de corrección; openness lo escala 0→este valor | Principal “cantidad de autotune” |
| `retuneSpeedMs` | Velocidad de atracción a la nota | Bajo = Robot/T-Pain; alto = Natural |
| `dryWet` | Mezcla señal seca/húmeda | Natural &lt; 1; T-Pain ≈ 1 |
| `key` + `scale` **o** `snapMode: chromatic` | Notas objetivo | Chromatic simplifica v1; key/scale mejora musicalidad |
| `transpose` (opcional mínimo) | Shift en semitonos | Útil para Robot / demos |

#### Diferenciación esperada de factory presets

| Preset | Feeling | Ajuste típico |
| --- | --- | --- |
| Natural | Corrección suave, casi invisible | strengthMax bajo, retune lento, dryWet &lt; 1 |
| Pop Soft | Pop ligero | strength medio, retune medio |
| Pop Hard | Pop agresivo | strength alto, retune rápido |
| Robot | Snap metálico / cuantizado | retune ~0–15 ms, dryWet 1 |
| T-Pain | Hard-tune clásico | strength alto, retune muy rápido, dryWet 1 |
| Custom | Slot usuario | Copia editable; defaults = Natural |

#### Diferidos (v1.1 / v2)
- Formant shift, humanize, vibrato, transition curve, noise gate avanzado, EQ, limiter look-ahead largo, A/B compare UI.

### 8.2 Settings

```json
{
  "language": "es",
  "panelCollapsed": false,
  "audio": {
    "inputDeviceId": "...",
    "outputDeviceId": "...",
    "bufferFrames": 256,
    "sampleRate": 48000,
    "wasapiMode": "shared"
  },
  "video": {
    "deviceId": "...",
    "mirror": true
  },
  "ui": {
    "accent": "green",
    "showSkeleton": true,
    "showFps": false
  },
  "lastPresetId": "natural"
}
```

Notas vs planes anteriores: `wasapiMode` (`shared` | `exclusive`) sustituye a `latencyHint` de Web Audio y a frames exclusivos del plan Tauri. Shared es el default estable; Exclusive es tradeoff documentado (menor latencia, dispositivo monopolizado).

### 8.3 Calibración

```json
{
  "version": 1,
  "closedOpennessRaw": 0.12,
  "openOpennessRaw": 0.88,
  "deadzone": 0.05,
  "smoothingMs": 80,
  "updatedAt": "ISO-8601"
}
```

**Mapeo:** `raw` → clamp a calibración → deadzone → smooth → `openness ∈ [0,1]`. Sin detección → `0`.

### 8.4 Persistencia
- Archivos locales en `%AppData%\CameraTune\` (o carpeta junto al portable).
- Formato: JSON legible (`System.Text.Json`).
- Sin cuenta de usuario / cloud en v1.

---

## 9. Arquitectura propuesta

### Diagrama lógico

```
┌─────────────────┐   openness 0..1    ┌──────────────────────────┐
│    Vision       │ ─────────────────► │  Audio Engine            │
│ OpenCvSharp cam │  (volatile float / │  NAudio WASAPI capture   │
│ + ONNX Hand     │   ConcurrentQueue) │  → Pitch/Autotune DSP    │
│ Landmarker      │                    │  → WASAPI render/monitor │
└────────▲────────┘                    └────────────▲─────────────┘
         │ frames                                   │ params
┌────────┴──────────────────────────────────────────┴─────────────┐
│                    App Core (WPF + services)                     │
│  Presets · Settings · Calibration · i18n · Device Mgmt          │
└──────────────────────────▲──────────────────────────────────────┘
                           │
                    ┌──────┴──────┐
                    │  WPF UI     │
                    │  (.NET 8)   │
                    └─────────────┘
```

### Módulos

| Módulo | Responsabilidad |
| --- | --- |
| **UI** | Layout WPF, panel, overlays, editor de presets, settings, i18n, estados de error/permisos |
| **Vision** | Captura webcam (OpenCvSharp), hand landmarker ONNX, métrica openness, calibración, datos de overlay — hilo/background, no UI thread |
| **Audio** | NAudio WASAPI in/out → cadena DSP pitch (SoundTouch.NET / NWaves / spike) → monitor; bypass, medidores, buffer size |
| **Presets** | Carga factory, CRUD usuario, validación de rangos, apply al motor de audio |
| **Settings** | Persistencia JSON, dispositivos, idioma, preferencias UI, modo WASAPI |
| **Host** | Proceso .NET único; empaquetado self-contained; sin shell Electron/Tauri |

### Separación crítica
- El **callback / hilo de audio NAudio** no debe bloquearse por el Dispatcher de WPF ni por inferencia ONNX/OpenCV.
- Vision → Audio publica un **float** de openness (campo volátil / `Interlocked` / ring buffer) + params de preset versionados (copiar snapshot al entrar al process).
- Visión corre en Task/BackgroundWorker o hilo dedicado; overlay se actualiza por marshaling ligero al UI thread (WriteableBitmap / DrawingVisual).
- UI **no** procesa samples de audio.

### Permisos Windows
- Cámara y micrófono: manejar denegación con pantalla de ayuda (“Activar en Configuración de Windows → Privacidad”).
- NAudio / OpenCvSharp fallarán de forma controlada si el OS bloquea el device; mostrar estado recuperable.

---

## 10. Stack tecnológico recomendado + alternativas

### Recomendación principal (v1 Windows) — C# + NAudio, sin MSVC C++

| Capa | Elección | Rationale |
| --- | --- | --- |
| Runtime | **.NET 8** (LTS) | Estable, self-contained publish, tooling maduro en Cursor |
| UI | **WPF** (default) | Maduro, animaciones/storyboards, dark theme fácil con recursos; DX simple en Cursor. **WinUI 3** = alternativa si se prioriza look moderno Windows 11 |
| Audio I/O | **NAudio** WASAPI Shared (default) / Exclusive (opción) | Path nativo Windows sin escribir C++; latencia competitiva |
| DSP pitch | **NAudio no basta solo** → v1 path: **SoundTouch.NET** y/o **NWaves** (+ spike de calidad); investigar NuGet con nativos **prebuilt** | Autotune creíble sin compilar C++ propio |
| Visión (primario) | **OpenCvSharp** (NuGet + runtimes) + **hand landmarker MediaPipe/ONNX** vía **Microsoft.ML.OnnxRuntime** | Evita MSVC: binarios precompilados en NuGet; landmarks → openness |
| Visión (plan B) | **WebView2** solo para pipeline de visión (MediaPipe JS) + bridge a C# | Si ONNX/OpenCvSharp se atasca; audio sigue en NAudio |
| Empaquetado | `dotnet publish` **win-x64 self-contained** single-folder | Copiar a otro PC; **no** C++ Build Tools |

**Por qué WPF (y no WinUI 3 como default):**
- Tooling y plantillas más simples en Cursor / CLI (`dotnet new wpf`).
- Animaciones, estilos y tema dark bien documentados; suficiente para panel profesional.
- WinUI 3 sigue como alt si se quiere Fluent más “Windows 11 nativo” más adelante.

**Por qué C# + NAudio (y no Electron / no Tauri):**
- Prioridad actual: **sonido profesional + fluidez** → WASAPI nativo vía NAudio supera Web Audio.
- Usuario rechazó **Visual Studio C++ Build Tools**, pero **aceptó** el path C# (.NET SDK ≠ workload MSVC C++).
- Tauri/Rust y Electron quedan como historia de migración; no son el path v1.

### Tradeoff WASAPI Shared vs Exclusive

| Modo | Pros | Contras |
| --- | --- | --- |
| **Shared** (default v1) | Compatible con otras apps; estable; latencia típica en banda ~30–80 ms | No el floor absoluto |
| **Exclusive** (opción settings) | Menor latencia potencial | Monopoliza el device; más frágil en algunos drivers |

### Pitch / autotune — camino v1 concreto

1. Passthrough NAudio (medir latencia real).
2. Integrar **SoundTouch.NET** (time-stretch/pitch) y/o **NWaves** (análisis + efectos) como candidatos NuGet.
3. Spike de calidad con voz cantada: Natural vs T-Pain distinguibles; revisar licencia y nativos prebuilt.
4. Si la calidad no basta: documentar alternativa (otro NuGet, port WASM→managed, o investigación propia) **sin** exigir MSVC en el flujo diario.
5. `openness` escala `strength` (y opcionalmente acerca `retuneSpeed`).

### Visión — primario vs plan B

| Enfoque | Cuándo |
| --- | --- |
| **Primario:** OpenCvSharp + ONNX Hand Landmarker (`Microsoft.ML.OnnxRuntime`) | Path default: todo managed + NuGet natives; sin MSVC |
| **Plan B:** WebView2 embebido solo para visión (MediaPipe JS) + IPC/bridge a C# | Si el modelo ONNX o OpenCvSharp dan problemas de integración; audio permanece NAudio |

### Alternativas descartadas o diferidas

| Opción | Cuándo |
| --- | --- |
| Electron + Web Audio | Histórico (v1.1 docs); latencia y techo DSP inferiores al path WASAPI |
| Tauri 2 + WASAPI Rust | Descartado como path requerido: exige MSVC en Windows |
| WinUI 3 como UI default | Alt documentada; WPF gana por tooling Cursor |
| JUCE / C++ nativo | Máximo control audio; UI más cara; **exige** toolchain C++ |
| Compilar MediaPipe C++ propio | Requiere MSVC; fuera de v1 |
| Python + MediaPipe + sounddevice | Solo spikes; no producto portable ideal |
| APO a nivel sistema | v2 si se quiere “todas las apps oyen el mic tuneado” |

### MIDI (nota breve, fuera de alcance)
MIDI out permitiría enviar CC de intensidad / program change de presets a un DAW o hardware. Útil como puente pro; **no** entra en v1.

---

## 11. Alcance v1 / v1.1 / v2

| Área | v1 (MVP demo) | v1.1 | v2 |
| --- | --- | --- | --- |
| Manos | 1 mano, openness continuo | Gestos discretos baratos (fist=bypass, peace=next preset) si el coste es bajo | 2 manos, más gestos |
| Autotune | Intensidad continua + 6 presets + params mínimos (NAudio + DSP NuGet) | Formant / humanize / gate; mejorar motor | Motor más musical; opciones exclusivas afinadas |
| UI | Panel WPF + cámara + editor dedicado + Record placeholder | Grabación real WAV, A/B | Temas, layouts, VU elaborados |
| Audio routing | Mic → app → monitor (WASAPI) | Mejor device UX; Exclusive pulido | Virtual cable / OBS |
| i18n | ES/EN | Más idiomas | — |
| MIDI | No | No (salvo spike) | MIDI out CC |
| Plataformas | Windows first | Endurecer portable | Otras plataformas exploratory (reescritura parcial) |

### Criterios de aceptación v1

La v1 se considera **aceptada** cuando:

1. En un PC Windows limpio (sin .NET instalado si el publish es self-contained), la app arranca, usa cámara y mic, y muestra feed + skeleton.
2. El wizard de calibración completa open/close y persiste.
3. Abrir/cerrar la mano cambia de forma audible y visible la intensidad; sin mano = sin efecto (dry / strength 0).
4. Los 6 presets suenan distintos de forma reconocible en una demo de 30 s.
5. El editor de presets permite cambiar al menos los params mínimos y guardar Custom / edits.
6. Panel colapsable; idioma ES↔EN sin reiniciar.
7. Record visible pero no funcional (o “coming soon”), sin crash.
8. Latencia percibida usable para cantar encima (**banda** §6: ~30–80 ms objetivo honesto) o juicio de demo estable sin eco imposible.
9. No hay terminal/logs como UI principal; look dark + verde presentable a un productor.
10. Desarrollo y packaging **no** requieren Visual Studio C++ Build Tools; **sí** .NET 8 SDK en la máquina de desarrollo.

---

## 12. Mapa de pantallas / componentes UI

### Pantallas / vistas
1. **Bootstrap / permisos** — checklist cámara + mic.
2. **Calibración** — pasos open/close.
3. **Main Stage** — panel + cámara (default).
4. **Preset Editor** — vista/tab dedicada.
5. **Settings** — dispositivos, buffer/WASAPI mode, idioma, recalibrar, about.
6. **Error / Device lost** — estados recuperables.

### Componentes clave (Main Stage)
- `AppShell` (header + layout)
- `ControlPanel` (collapsible)
  - `IntensityMeter`
  - `PresetSelector`
  - `TransportBar` (Bypass, Record placeholder)
  - `LatencyBadge`
  - `CalibrateButton`
- `CameraStage`
  - `VideoFeed`
  - `HandOverlay` (skeleton, bbox, label)
- `LanguageToggle`
- `SettingsDrawer` o vista Settings

### Preset Editor
- `PresetList`
- `ParamForm` (sliders/selects mínimos)
- `SaveActions` (Save, Save as Custom, Reset factory)
- Preview: vuelve a Main o monitor siempre activo en background

---

## 13. Métricas de éxito v1

| Métrica | Meta |
| --- | --- |
| Time-to-first-sound | &lt; 30 s tras conceder permisos |
| Demo “wow” | Un oyente externo identifica cambio mano↔efecto en &lt; 10 s |
| Diferenciación presets | ≥ 4 de 6 presets distinguibles a oído por el creador |
| Estabilidad sesión | 10 min continuos sin crash ni drift grave de audio |
| Latencia | Dentro de banda §6 (~30–80 ms) en hardware de desarrollo con auriculares |
| Portabilidad | Copiar publish folder a segundo PC Windows y correr con ≤ 5 min de setup |
| Presentabilidad | El creador está cómodo abriendo la app delante del productor amigo |
| Toolchain | Clone → `dotnet restore` → `dotnet run` **sin** MSVC C++ Build Tools |

---

## 14. Riesgos y mitigaciones

| Riesgo | Impacto | Mitigación |
| --- | --- | --- |
| Latencia WASAPI Shared > expectativa Exclusive | Demo menos “pro” | Shared default estable; Exclusive opcional; auriculares; buffer pequeño documentado; badge honesto |
| Calidad pitch pobre (SoundTouch/NWaves no = Autotune comercial) | Autotune “roto” o poco musical | Spike C obligatorio; asumir voz monofónica; chromatic primero; comunicar “demo creíble” |
| Nativos NuGet incompletos / licencia | Bloqueo distribución | Preferir paquetes con runtimes win-x64 prebuilt; revisar licencia antes de mergear |
| Detección de mano inestable (luz, fondo, ángulo) | Intensidad nerviosa | Calibración + deadzone + smoothing; resolución adaptativa; mensaje “mejor iluminación”; plan B WebView2 |
| ONNX / OpenCvSharp pesados en CPU | FPS bajos + audio glitches | Hilo visión separado; bajar resolución; **nunca** DSP en UI thread |
| Underruns si el process de audio hace allocs | Glitches | Prealloc buffers; evitar GC en hot path; medir Spike A |
| Expectativa tipo Antares comercial | Decepción | Comunicar “demo musical creíble”, no plugin flagship |
| Tentación de compilar C++ propio “solo un momentito” | Vuelve el bloqueo MSVC | Regla dura v1: solo NuGet prebuilt / managed; sin MSVC en flujo diario |
| Confusión .NET SDK vs C++ Build Tools | Usuario cree que “necesita Visual Studio completo” | Documentar explícitamente: **SDK .NET 8 sí; workload C++ no** |

---

## 15. Decisiones cerradas vs abiertas

### Cerradas
- Producto: desktop, una ventana, panel izq. + cámara der.
- Audio in: **micrófono del usuario**; out: monitor realtime.
- Openness → intensidad continua; sin mano → 0.
- Una mano en v1; calibración open/close.
- Presets: Natural, Pop Soft, Pop Hard, Robot, T-Pain, Custom.
- Editor de presets: **vista/tab dedicada**.
- Record: placeholder en v1.
- i18n ES/EN; tema dark + verde.
- Windows first; portable self-contained.
- **Sonido profesional + fluidez / latencia** ganan frente a belleza cuando hay conflicto.
- MIDI out: fuera de alcance ahora.
- **Stack v1:** **.NET 8 + WPF + NAudio (WASAPI) + OpenCvSharp + ONNX Hand Landmarker + DSP NuGet (SoundTouch.NET / NWaves + spike)**.
- **Visual Studio C++ Build Tools: NO requerido.** **.NET 8 SDK: sí requerido.**
- Electron y Tauri: **no** path v1 (ver historial en `MIGRACION-STACK.md`).

### Abiertas (defaults recomendados — se pueden cambiar al codear)

| Tema | Default adoptado en esta spec | Alternativa |
| --- | --- | --- |
| UI framework | **WPF** | WinUI 3 |
| DSP pitch v1 | **SoundTouch.NET y/o NWaves** tras spike | Otro NuGet prebuilt / implementación propia managed |
| Visión | **OpenCvSharp + ONNX landmarker** | WebView2 solo-visión (plan B) |
| WASAPI mode default | **Shared** | Exclusive en settings |
| Escala musical v1 | **Chromatic + key/scale opcionales** en editor | Forzar key desde el día 1 |
| Cambio de preset | **Inmediato** | Crossfade 20–50 ms |
| Ubicación datos | **AppData** + opción portable side-by-side | Solo portable |
| Nombre del paquete / exe | `Camera Tune` / `CameraTune` | Por definir branding final |
| Medición exacta de latencia | Badge vía buffer size + estimación WASAPI | Round-trip medido con chirp (v1.1) |

---

## 16. Próximos pasos sugeridos (orden de implementación)

Cuando se empiece a codear, orden recomendado:

1. **Scaffold .NET 8 WPF** + layout Main (panel + placeholder video) + recursos dark/verde + i18n stub ES/EN.
2. **Cámara** (OpenCvSharp) + overlay vacío; luego **ONNX hand landmarker** + label + bbox.
3. **Métrica openness** + wizard calibración + regla “sin mano = 0” + meter UI.
4. **NAudio** passthrough (WASAPI Shared mic → out) midiendo latencia; UI de devices/buffer.
5. **DSP v0**: pitch detect/shift vía SoundTouch.NET / NWaves; cablear `openness → strength`.
6. **Presets factory** (6) con params mínimos + switcher en panel.
7. **Preset Editor** dedicada + persistencia JSON + i18n completo.
8. **Polish**: collapse panel, estados de error, Record placeholder, `dotnet publish` self-contained.
9. **Hardening**: sesión 10 min, segundo PC, checklist de aceptación §11.
10. **v1.1 backlog**: gestos discretos baratos, grabación, formant/humanize; Exclusive afinado.

### Spikes técnicos (1–2 días cada uno, antes de sobre-invertir)
- Spike A: mic→out **NAudio WASAPI** latencia real Shared (y Exclusive opcional) en el hardware del creador.
- Spike B: OpenCvSharp + ONNX hand landmarker FPS + openness estable en la webcam real (o validar plan B WebView2).
- Spike C: calidad subjetiva **SoundTouch.NET / NWaves** (u otro NuGet) con voz cantada (Natural vs T-Pain); licencia + nativos win-x64.

---

## Apéndice A — Derivación de “openness” (orientativo)

A partir de landmarks del hand landmarker (MediaPipe/ONNX):

1. Distancia media de las puntas de los dedos (índice–meñique; opcionalmente pulgar) al centro de la palma / wrist.
2. Normalizar por tamaño de mano (p. ej. distancia wrist–middle_mcp) para invariancia a distancia a cámara.
3. Mapear con calibración closed/open → `[0,1]`.
4. EMA / one-euro filter ligero.

El valor mostrado en overlay debe ser el **mismo** (o el pre-suavizado etiquetado) que alimenta el audio tras calibración.

---

## Apéndice B — Glosario

| Término | Significado |
| --- | --- |
| Openness | Apertura de la mano normalizada 0–1 |
| Strength | Cantidad de corrección de pitch |
| Retune speed | Qué tan rápido el pitch se “pega” a la nota objetivo |
| Dry/Wet | Mezcla voz original vs procesada |
| NAudio | Biblioteca .NET de audio; WASAPI capture/render en Windows |
| WASAPI Shared / Exclusive | Modos de audio Windows; Shared = default v1 |
| ONNX Runtime | Inferencia de modelos (hand landmarker) sin compilar C++ propio |
| OpenCvSharp | Bindings .NET de OpenCV vía NuGet con runtimes |
| Bypass | Efecto desactivado; se oye dry |
| MSVC / C++ Build Tools | Toolchain C++ de Visual Studio; **no** requerida para el stack v1 |
| .NET 8 SDK | Toolchain de desarrollo C#; **sí** requerido en la máquina de desarrollo |

---

## Apéndice C — Historial de revisiones

| Versión | Fecha | Cambio |
| --- | --- | --- |
| 1.0 | 2026-03-27 | Spec inicial: Tauri 2 + WASAPI nativo + MediaPipe |
| 1.1 | 2026-12-05 | Replan a Electron + Vite + React + Web Audio/AudioWorklet; sin MSVC; NF latencia web |
| 1.2 | 2026-12-05 | Replan a **.NET 8 + WPF + NAudio + OpenCvSharp/ONNX**; latencia ~30–80 ms; sin C++ Build Tools; ver `MIGRACION-STACK.md` |

---

*Fin de la especificación v1.2. Este documento es la fuente de verdad de producto hasta que se versionen cambios explícitos.*
