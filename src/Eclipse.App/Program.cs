using Eclipse.Configuration;
using Eclipse.Core;
using Eclipse.Logging;

var logger = new EclipseLogger();
logger.Startup();

try
{
    // Minimal bootstrap. This only proves the modules are wired together.
    // No orchestration logic is implemented yet — that comes in a later phase.
    var core = new EclipseCore();
    core.Initialize();
    logger.Info($"{core.Name} foundation loaded successfully.", "Core");

    // Load centralized configuration (creates config/appsettings.json with
    // defaults if it doesn't exist yet).
    var configManager = new EclipseConfigManager();
    var config = configManager.Config;
    logger.Info($"Environment: {config.General.Environment}", "Configuration");
    logger.Info($"Theme: {config.Theme.Mode}", "Configuration");

    if (!config.Voice.Enabled)
    {
        logger.Warning("Voice module is disabled in configuration.", "Voice");
    }
}
catch (Exception ex)
{
    logger.Error("Unhandled error during startup.", ex, "Core");
}
finally
{
    logger.Shutdown();
}
