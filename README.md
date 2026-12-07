# Nova AI (v1 Jarvis → v2 Eclipse → v3 Nova)

A Windows personal AI assistant & modular **.NET 8 WPF** Command Center, documenting three full generational rewrites in one repository.

## Version Lineage

| Generation | Tags | Stack | Highlights |
|---|---|---|---|
| **v1 — Jarvis** | `v1.0.0-jarvis` → `v1.2.0-jarvis` | Python, Tkinter, SpeechRecognition, pyttsx3 | Hands-free desktop voice assistant with continuous-listening mode and optional Claude AI responses. |
| **v2 — Eclipse** | `v2.0.0-eclipse-vault` → `v2.4.2-eclipse-phase1.3` | Electron / JS → C# (.NET) | Evolved from a V.A.U.L.T.-inspired particle-sphere Electron dashboard (`v2.0`–`v2.3`) into a 13-module C# `.NET` orchestrator foundation (`v2.4`). |
| **v3 — Nova** | `v3.0.0-nova-ui` → `v3.1.0-nova` | C# (.NET 8), WPF, NAudio, System.Speech | Custom WPF UI/motion/voice visualizer (`v3.0`) expanded into a full `.NET 8` (`net8.0-windows`) Command Center with `WorkflowCanvas`, `SpotifyWidget`, `SystemMonitorCard`, `EarthGlobeElement`, `TaskManagerPanel`, `AutomationEngine`, and `BrowserLauncher`. |

## Build & Run (v3 Nova on Windows)
1. Copy `Data/api_keys.example.json` to `Data/api_keys.json` and add your keys locally (gitignored).
2. Build and run with the .NET 8 SDK:
   ```bash
   dotnet build Nova.csproj
   dotnet run --project Nova.csproj
   ```

See [ARCHITECTURE.md](ARCHITECTURE.md) for module details.
