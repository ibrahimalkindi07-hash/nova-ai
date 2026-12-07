using System.Text.Json;

namespace Eclipse.Configuration;

/// <summary>
/// Centralized access point for Eclipse's configuration.
///
/// Loads <see cref="EclipseConfig"/> from a JSON file on disk (default:
/// config/appsettings.json), creating a default file the first time it runs.
/// All modules should read settings through an instance of this class
/// rather than parsing config files themselves.
/// </summary>
public class EclipseConfigManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _configFilePath;

    public EclipseConfig Config { get; private set; }

    public EclipseConfigManager(string configFilePath = "config/appsettings.json")
    {
        _configFilePath = configFilePath;
        Config = Load();
    }

    /// <summary>
    /// Loads configuration from disk. If no file exists yet, a default
    /// configuration is created and saved so the app has something to run with.
    /// </summary>
    public EclipseConfig Load()
    {
        if (!File.Exists(_configFilePath))
        {
            var defaultConfig = new EclipseConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        var json = File.ReadAllText(_configFilePath);
        var loaded = JsonSerializer.Deserialize<EclipseConfig>(json, JsonOptions);
        return loaded ?? new EclipseConfig();
    }

    /// <summary>
    /// Reloads configuration from disk, discarding any in-memory changes
    /// that haven't been saved.
    /// </summary>
    public void Reload()
    {
        Config = Load();
    }

    /// <summary>
    /// Saves the given configuration (or the current in-memory one) to disk.
    /// </summary>
    public void Save(EclipseConfig? config = null)
    {
        config ??= Config;

        var directory = Path.GetDirectoryName(_configFilePath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(_configFilePath, json);

        Config = config;
    }
}
