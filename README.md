# Eclipse

Eclipse is a personal AI Orchestrator. It is **not** an AI model itself —
it coordinates AI models, Windows automation, browser automation, memory,
voice, and (in the future) Android integration.

This repository currently contains **Phase 1: Foundation & Project Structure**
only. No orchestration logic has been implemented yet — each module is a
clean, independent, empty shell ready for future development.

## Structure

```
Eclipse/
├── Eclipse.sln
├── config/                    # Configuration files (Configuration)
├── logs/                      # Runtime logs (Logs)
├── data/                      # Persistent data (Data)
├── assets/                    # Static assets (Assets)
└── src/
    ├── Eclipse.Configuration/ # Centralized configuration system
    ├── Eclipse.Logging/       # Centralized logging system
    ├── Eclipse.Core/          # Central orchestrator
    ├── Eclipse.UI/            # User interface layer
    ├── Eclipse.Voice/         # Voice input/output
    ├── Eclipse.AIRouter/      # AI model routing
    ├── Eclipse.Memory/        # Memory storage/retrieval
    ├── Eclipse.Automation/    # General automation
    ├── Eclipse.Browser/       # Browser automation
    ├── Eclipse.WindowsControl/# Windows OS automation
    ├── Eclipse.Plugins/       # Plugin system/contracts
    ├── Eclipse.Utilities/     # Shared helpers
    └── Eclipse.App/           # Minimal executable host (wires modules together)
```

## Design Principles

- Every module is an **independent class library** with its own `.csproj`.
- Modules have **no cross-dependencies** on each other (except `Eclipse.App`,
  which references all modules purely to prove they wire together).
- Each module is a placeholder — ready to be expanded in later phases without
  requiring a rewrite of the structure.
- `Eclipse.Plugins` defines an `IEclipsePlugin` contract so future plugins can
  extend Eclipse without touching core code.

## Requirements

- .NET 8 SDK

## Build

```bash
dotnet build Eclipse.sln
```

## Run

```bash
dotnet run --project src/Eclipse.App/Eclipse.App.csproj
```

## Configuration

`Eclipse.Configuration` is the single source of truth for settings across all
modules. It loads/saves `config/appsettings.json`, which holds:

- **General** — app name, environment, version
- **Paths** — config/data/logs/assets/plugins locations
- **ApiKeys** — placeholder-only slots for future AI providers (no real keys)
- **Voice** — engine, language, rate, volume
- **Theme** — UI mode, accent color, font
- **Models** — placeholder AI model/provider settings for the AI Router

See `src/Eclipse.Configuration/README.md` for usage details.

## Logging

`Eclipse.Logging` is the single logging system every module writes through.
It covers startup, shutdown, information, warnings, and errors, all
formatted as one readable line:

```
[2026-08-07 11:52:03] [INFO] [Core] Eclipse foundation loaded successfully.
```

Logs go to both the console (color-coded by severity) and a daily file in
`logs/eclipse-yyyy-MM-dd.log`. See `src/Eclipse.Logging/README.md` for usage
details.

## Status

**Phase 1 — Foundation & Project Structure**, plus a centralized
**Configuration System** and a centralized **Logging System**. No AI
integration, automation logic, memory logic, or plugin implementations
exist yet. This is scaffolding only, by design.
