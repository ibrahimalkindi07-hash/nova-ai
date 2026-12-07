# Eclipse.Logging

Centralized logging system for Eclipse. Every module logs through this
instead of writing to the console or files directly.

## Contents

- **`LogLevel`** — `Information`, `Warning`, `Error`.
- **`LogEntry`** — one log record; formats itself as a single readable line:
  ```
  [2026-08-07 11:52:03] [INFO] [Core] Eclipse foundation loaded successfully.
  ```
- **`IEclipseLogSink`** — contract for a log destination. Add new sinks
  (a UI panel, a remote log server, etc.) later without touching anything
  else.
- **`Sinks/ConsoleLogSink`** — prints to the console, color-coded by
  severity (gray for info, yellow for warnings, red for errors).
- **`Sinks/FileLogSink`** — appends to `logs/eclipse-yyyy-MM-dd.log`, one
  file per day, so logs stay readable instead of growing forever.
- **`EclipseLogger`** — the class every module actually calls. Writes to
  every configured sink at once (console + file by default).

## Usage

```csharp
var logger = new EclipseLogger();

logger.Startup();                          // "[INFO] [Startup] Eclipse is starting up."
logger.Info("Configuration loaded.", "Configuration");
logger.Warning("No voice engine configured.", "Voice");
logger.Error("Failed to reach AI provider.", "AIRouter");
logger.Shutdown();                         // "[INFO] [Shutdown] Eclipse is shutting down."
```

Logging an exception:

```csharp
try
{
    // ...
}
catch (Exception ex)
{
    logger.Error("Failed to load plugin.", ex, "Plugins");
}
```

## Adding a new log destination

1. Implement `IEclipseLogSink`.
2. Pass an instance of it into `new EclipseLogger(sinks: new[] { ... })`.

No changes to `EclipseLogger`, `LogEntry`, or existing sinks are needed.
