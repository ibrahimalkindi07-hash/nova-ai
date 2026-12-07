using System.Collections.Generic;
using Nova.Core;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Holds every registered IWindowsCommandHandler, keyed by the one
    /// WindowsActionType it handles. PcCommandHandler is the only thing
    /// that queries this — adding a new capability is one Register call
    /// at composition time, nothing here or in PcCommandHandler's
    /// dispatch logic needs to change.
    /// </summary>
    public class WindowsCommandRegistry
    {
        private readonly Dictionary<WindowsActionType, IWindowsCommandHandler> _handlers = new();

        public void Register(IWindowsCommandHandler handler)
        {
            _handlers[handler.ActionType] = handler;
        }

        public IWindowsCommandHandler? Get(WindowsActionType actionType)
        {
            return _handlers.TryGetValue(actionType, out var handler) ? handler : null;
        }
    }
}
