# Camera Tune

App de escritorio donde gestos de mano por webcam controlan el **autotune del micrófono** en tiempo real, con presets y UI oscura profesional.

> Una ventana: panel de control a la izquierda + cámara con hand-tracking a la derecha. La apertura de la palma modula la intensidad del efecto.

## Estado

**v1 (Fase 6) lista:** polish de UI + `dotnet publish` self-contained win-x64. MediaPipe Hands **vendored** (portable offline). Backlog v1.1+ en [`docs/FASES.md`](docs/FASES.md).

## Requisitos de desarrollo

- **.NET 8 SDK** (`dotnet --version` → 8.x)
- Windows 10/11
- Webcam + micrófono
- **Auriculares** (recomendado) para probar audio sin feedback
- **No** hace falta Visual Studio C++ Build Tools
- **WebView2 Runtime** (Evergreen; suele venir en Win10/11)

## Cómo ejecutar (desarrollo)

```powershell
dotnet restore
dotnet run --project src/CameraTune
```

O desde la raíz de la solución:

```powershell
dotnet build
dotnet run --project src/CameraTune/CameraTune.csproj
```

### Uso mínimo (demo)

1. Permite **cámara** y **micrófono** en Configuración → Privacidad y seguridad.
2. Conecta **auriculares**.
3. Si aparece el wizard: cierra la mano → abre la palma → confirma.
4. Elige mic/salida en el panel; preset por defecto **Natural**.
5. Canta: abrir la mano sube el autotune; sin mano / cerrada = dry.
6. **Bypass** = efecto off (oyes dry). **Grabar** está desactivado (“Próximamente”).

### Editor de presets y ajustes

1. Panel → **Editar presets…** (lista + parámetros DSP).
2. Header **⚙** → Ajustes: idioma, mic/salida, Exclusive, buffers, cámara, panel, recalibrar.
3. ES|EN en el header cambia la UI al instante (persistido).
4. Datos en `%AppData%\CameraTune\`.

Calidad / WebView2 / vendor Hands: [`docs/HAND-TRACKING.md`](docs/HAND-TRACKING.md).

## Publicar (portable self-contained)

En la máquina de **build** (solo .NET 8 SDK; **sin** MSVC C++):

```powershell
.\scripts\publish.ps1
```

Equivalente manual:

```powershell
dotnet publish src/CameraTune -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish/win-x64
```

Salida: carpeta `publish/win-x64/` con `CameraTune.exe`, runtime .NET, nativos NuGet y `Assets/HandTracking/` (incl. vendor MediaPipe).

### Cómo distribuir a otro PC

1. Copia **toda** la carpeta `publish/win-x64` (USB, zip, red…); no hace falta instalar .NET en el destino.
2. En el PC destino (Windows 10/11 64-bit): ejecuta `CameraTune.exe`.
3. Si falta WebView2: instala [Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).
4. Concede permisos de cámara/mic si Windows lo pide; calibra la mano; usa auriculares.

> Single-folder (no single-file) a propósito: WebView2 + assets locales resuelven de forma fiable junto al exe.

Refrescar vendor Hands (solo desarrollo, con red):

```powershell
.\scripts\vendor-hands.ps1
```

## Estructura

```
CameraTune.sln
docs/                 SPEC, fases, setup, hand-tracking
scripts/              publish.ps1, vendor-hands.ps1
publish/win-x64/      (generado) carpeta portable
src/CameraTune/       App WPF (.NET 8)
  UI/                 AppShell, ControlPanel, CameraStage, PresetEditor, Settings, CalibrationWizard
  Vision/             Openness, calibración, bridge landmarks (WebView2)
  Audio/              WASAPI + PitchCorrector (SoundTouch + YIN)
  Presets/            Factory + catálogo + presets.json (overrides)
  Settings/           settings.json (idioma, devices, WASAPI, panel…)
  Assets/HandTracking/ MediaPipe Hands host + vendor WASM
  Assets/Models/      Zoo ONNX legado (no primario)
  Themes/             Tokens dark + ComboBox/Slider dark
  Localization/       Strings ES/EN
```

## Documentación

- **[docs/SPEC.md](docs/SPEC.md)** — especificación completa
- **[docs/FASES.md](docs/FASES.md)** — plan por fases
- **[docs/HAND-TRACKING.md](docs/HAND-TRACKING.md)** — visión / MediaPipe / vendor
- **[docs/SETUP-CURSOR.md](docs/SETUP-CURSOR.md)** — toolchain Cursor / .NET SDK
- **[docs/MIGRACION-STACK.md](docs/MIGRACION-STACK.md)** — historial de stack

## Plataforma

Windows primero (carpeta portable vía `dotnet publish` self-contained win-x64). **Sin Visual Studio C++ Build Tools**; hace falta **.NET 8 SDK** solo en la máquina de desarrollo.

## Stack (ver spec)

**.NET 8 · WPF · WebView2 + MediaPipe Hands (WASM vendored) · NAudio (WASAPI) · SoundTouch.Net + NWaves (pitch)** · UI dark + acento verde · i18n ES/EN.

> Latencia: objetivo honesto ~30–80 ms I/O + overhead DSP. Prioridad: sonido profesional + fluidez. Ver SPEC §6. Sin telemetría (NF-S01).

### DSP / licencias (Fase 4)

| Paquete | Rol | Licencia | Nativos |
| --- | --- | --- | --- |
| **SoundTouch.Net** 2.3.2 | Pitch shift realtime (managed rewrite) | LGPL-2.1 | Ninguno (pure C#) |
| **NWaves** 0.9.6 | Detección F0 (YIN) | MIT | Ninguno |

Tradeoff: calidad menor que plugins comerciales; suficiente para distinguir Natural vs T-Pain a oído.
