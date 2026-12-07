using Eclipse.Configuration;
using Eclipse.Core;

// Minimal bootstrap. This only proves the modules are wired together.
// No orchestration logic is implemented yet — that comes in a later phase.
var core = new EclipseCore();
core.Initialize();

// Load centralized configuration (creates config/appsettings.json with
// defaults if it doesn't exist yet).
var configManager = new EclipseConfigManager();
var config = configManager.Config;

Console.WriteLine($"{core.Name} foundation loaded successfully.");
Console.WriteLine($"Environment: {config.General.Environment}");
Console.WriteLine($"Theme: {config.Theme.Mode}");
Console.WriteLine($"Voice enabled: {config.Voice.Enabled}");
