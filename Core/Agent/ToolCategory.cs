namespace Nova.Core.Agent
{
    /// <summary>
    /// The kind of work a tool does. Used by the planner to bias
    /// tool selection when the objective's wording is ambiguous, and
    /// by the UI to show what category of action Nova is currently
    /// performing.
    /// </summary>
    public enum ToolCategory
    {
        /// <summary>Generic / not category-specific.</summary>
        General,

        /// <summary>Open, close, switch to, or query a Windows application.</summary>
        Windows,

        /// <summary>File system: search, open, copy, rename, create folder, read metadata.</summary>
        FileSystem,

        /// <summary>Web browser: open a URL, search a topic.</summary>
        Browser,

        /// <summary>Memory: remember a fact, recall what we know.</summary>
        Memory,

        /// <summary>Voice: speak a phrase aloud, set the active voice profile.</summary>
        Voice,

        /// <summary>Widget: show a UI widget in Nova (News, etc.).</summary>
        Widget,

        /// <summary>Run a named workflow (Automation engine).</summary>
        Automation,

        /// <summary>Operating-system process listing and metadata.</summary>
        Process,

        /// <summary>Run a local command (with confirmation gate for destructive ones).</summary>
        Shell,

        /// <summary>Read system information (time, OS, memory, disk, network, etc.).</summary>
        SystemInfo,

        /// <summary>Look something up externally (web search, web fetch, etc.).</summary>
        Research
    }
}
