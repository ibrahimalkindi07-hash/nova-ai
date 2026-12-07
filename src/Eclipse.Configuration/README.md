# Eclipse.Configuration

Centralized configuration system for Eclipse. Every other module reads its
settings through this module instead of parsing files itself.

## Contents

- **`EclipseConfig`** — the root configuration object, made up of independent
  sections:
  - `General` — app name, environment, version
  - `Paths` — config/data/logs/assets/plugins folder locations
  - `ApiKeys` — placeholder-only API key slots for future AI providers
  - `Voice` — voice engine, language, rate, volume for the Voice module
  - `Theme` — UI theme mode, accent color, font
  - `Models` — placeholder AI model/provider settings for the AI Router
- **`EclipseConfigManager`** — loads `EclipseConfig` from
  `config/appsettings.json`, creates a default file if none exists, and
  exposes `Load()`, `Reload()`, and `Save()`.

## Usage

```csharp
var configManager = new EclipseConfigManager(); // defaults to config/appsettings.json
var config = configManager.Config;

Console.WriteLine(config.General.AppName);
Console.WriteLine(config.Theme.Mode);

// Change something and persist it
config.Theme.Mode = "Light";
configManager.Save();
```

## Adding a new settings category

1. Add a new class under `Sections/`.
2. Add a property for it on `EclipseConfig`.

No other code needs to change — `EclipseConfigManager` serializes/deserializes
whatever shape `EclipseConfig` has.

## Security note

`ApiKeySettings` holds **placeholders only** (e.g. `"PLACEHOLDER_API_KEY"`).
Do not put real API keys in `appsettings.json` since it is checked into
source control. Real keys should come from environment variables, a secrets
manager, or a local, git-ignored override — that wiring is a future phase,
not part of this foundation.
