using System.Collections.Generic;

namespace Nova.Plugins
{
    /// <summary>
    /// Prepares the structure for managing Nova plugins.
    /// Registration is functional; plugin discovery/loading from disk
    /// will be implemented in a future phase. No actual plugins exist yet.
    /// </summary>
    public class PluginManager
    {
        private readonly List<IPlugin> _plugins = new List<IPlugin>();

        public IReadOnlyList<IPlugin> LoadedPlugins => _plugins;

        public void RegisterPlugin(IPlugin plugin)
        {
            _plugins.Add(plugin);
        }

        public void LoadPlugins()
        {
            // Plugin discovery and dynamic loading from the Plugins folder
            // will be implemented in a future phase.
        }
    }
}
