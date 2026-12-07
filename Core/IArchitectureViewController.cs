namespace Nova.Core
{
    /// <summary>
    /// Contract for showing / hiding the on-request connection
    /// diagram Nova draws when the user asks "show me how Nova is
    /// connected" (or "show architecture", "show connections", etc.).
    /// Lives in Core so the Orchestrator's PC-command path can call it
    /// without depending on the UI layer directly — same pattern
    /// <see cref="IWidgetLauncher"/> uses for the widget system.
    /// </summary>
    public interface IArchitectureViewController
    {
        /// <summary>True when the diagram is currently visible on screen.</summary>
        bool Visible { get; }

        /// <summary>Brings the diagram on screen (no-op if already visible).</summary>
        void Show();

        /// <summary>Hides the diagram (no-op if already hidden).</summary>
        void Hide();

        /// <summary>Convenience: flips the current visibility state.</summary>
        void Toggle();
    }
}
