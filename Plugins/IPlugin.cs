namespace Nova.Plugins
{
    /// <summary>
    /// Contract that any future Nova plugin must implement.
    /// No plugins are implemented yet — this only defines the shape
    /// that future plugin modules will follow.
    /// </summary>
    public interface IPlugin
    {
        string Name { get; }
        string Version { get; }

        void Initialize();
    }
}
