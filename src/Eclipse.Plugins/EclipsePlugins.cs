namespace Eclipse.Plugins;

/// <summary>
/// Placeholder plugin contract. Future plugins will implement this interface
/// so Eclipse can be extended without modifying core code.
/// </summary>
public interface IEclipsePlugin
{
    string Name { get; }
}
