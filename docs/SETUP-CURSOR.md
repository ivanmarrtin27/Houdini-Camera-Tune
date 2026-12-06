# Camera Tune — Cursor / toolchain setup

Log de setup local para desarrollo con el stack **.NET 8 + WPF + NAudio** (sin Electron, sin Tauri; **sin Visual Studio C++ Build Tools**).  
Fecha de revisión: 2026-12-05.

Ver stack y motivos: [`SPEC.md`](SPEC.md) §10 · [`MIGRACION-STACK.md`](MIGRACION-STACK.md).

---

## Qué necesitas para el stack nuevo (v1)

| Requisito | ¿Obligatorio? | Notas |
| --- | --- | --- |
| **.NET 8 SDK** | **Sí** | Único toolchain duro para scaffold, `dotnet run` y `dotnet publish` |
| Cursor + extensión C# | Recomendado | En Cursor: **anysphere.csharp**; en VS Code marketplace: C# Dev Kit / C# |
| Git | Recomendado | Versionado del repo |
| Webcam + micrófono | Sí para spikes/fases 1–4 | Hardware real |
| Auriculares | Recomendado | Evitar feedback al medir latencia WASAPI |
| **Visual Studio C++ Build Tools / MSVC** | **No** | No requerido: managed + NuGets con nativos prebuilt (NAudio, OpenCvSharp, OnnxRuntime, SoundTouch, etc.) |
| Node.js / npm | **No** para path v1 | Quedó del plan Electron; opcional solo si se usa plan B WebView2 con tooling front |
| Rust / rustup / cargo | **No** | Quedó del plan Tauri |
| Visual Studio IDE completo | No obligatorio | El SDK + Cursor bastan; VS Community es opcional |

### Verificación rápida

```powershell
dotnet --version
# Debe mostrar 8.x (SDK)
```

Si falta: instalar [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) o `winget install Microsoft.DotNet.SDK.8`.

---

## Ya instalado en esta máquina (2026-12-05)

### Toolchain

| Tool | Version / status | ¿Necesario? |
| --- | --- | --- |
| **.NET 8 SDK** | **8.0.428** (winget `Microsoft.DotNet.SDK.8`) | **Sí** |
| Node.js / npm | v22.x / 10.x (histórico Electron) | **No** para path C# v1 |
| rustup / rustc / cargo | instalados | **No** |
| MSVC C++ Build Tools | incompleto / rechazado por el usuario | **No requerido** |
| WebView2 Runtime | suele venir con Windows 11 / Edge | Solo si se activa plan B visión |

### Cursor extensions

| Extension | ID | Notas |
| --- | --- | --- |
| **C#** (Cursor) | `anysphere.csharp` | Instalado; trae runtime .NET helper |
| C# Dev Kit (VS Code) | `ms-dotnettools.csdevkit` | No disponible vía `cursor --install-extension` en este entorno; instalar desde marketplace si se usa VS Code |
| C# (Microsoft) | `ms-dotnettools.csharp` | Idem; alternativa ligera en VS Code |
| Tauri / rust-analyzer | instalados históricamente | No necesarios para v1 |

### Agent skills (global → `~\.agents\skills\`)

| Skill | Source | Relevancia ahora |
| --- | --- | --- |
| `frontend-design` | [anthropics/skills](https://github.com/anthropics/skills) | Parcial — UI dark+verde (adaptar a WPF, no React web) |
| `vercel-react-best-practices` | [vercel-labs/agent-skills](https://github.com/vercel-labs/agent-skills) | **Baja** — stack ya no es React/Electron |
| `tauri-v2` | [nodnarbnitram/claude-code-extensions](https://github.com/nodnarbnitram/claude-code-extensions) | Histórico / no path v1 |
| `rust-best-practices` | [apollographql/skills](https://github.com/apollographql/skills) | Histórico / no path v1 |

**Nota skills C#:** no hay un skill C#/WPF/NAudio canónico; **no es blocker**. Usar Context7 (MCP) para docs cuando se codee.

### Scaffold (Fase 0)

Hecho: solución `CameraTune.sln` + proyecto `src/CameraTune` (WPF net8.0-windows). Ver README raíz.

---

## Manual steps (si partes de cero en otra máquina)

### 1. Instalar / verificar .NET 8 SDK

```powershell
winget install Microsoft.DotNet.SDK.8
dotnet --list-sdks
```

Abrir un **nuevo** terminal de Cursor tras instalar.

### 2. Extensión C# en Cursor

```powershell
cursor --install-extension anysphere.csharp
```

O desde marketplace: buscar **C#**.

### 3. Visual Studio C++ Build Tools / MSVC — **NO requerido**

- **.NET 8 SDK ≠ Visual Studio C++ workload.** Puedes desarrollar solo con SDK + Cursor.
- Si en el futuro se acepta compilar MediaPipe/C++ propio, entonces sí haría falta MSVC — fuera de alcance v1.

### 4. Context7 MCP (opcional, útil)

```powershell
npx ctx7 setup --cursor -y
```

Completar login en el navegador y reiniciar Cursor / recargar MCP.

---

## Useful commands

```powershell
dotnet --list-sdks
dotnet restore
dotnet run --project src/CameraTune
dotnet build
dotnet publish src/CameraTune -c Release -r win-x64 --self-contained true
cursor --list-extensions
```

---

## Resumen para el usuario

1. **.NET 8 SDK** instalado y verificado (`8.0.428` en esta máquina).
2. Extensión **anysphere.csharp** en Cursor.
3. **No** instales Visual Studio C++ Build Tools solo por Camera Tune v1.
4. Fase 0 scaffold: `dotnet run --project src/CameraTune`.
