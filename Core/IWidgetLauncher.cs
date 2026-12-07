namespace Nova.Core
{
    /// <summary>
    /// Contract for showing a widget inside Nova by name. Lets
    /// PcCommandHandler (Orchestrator) ask for a widget to open without
    /// depending on the concrete WPF widget host — the UI layer is the
    /// only thing that implements this.
    /// </summary>
    public interface IWidgetLauncher
    {
        /// <summary>
        /// Shows the named widget inside Nova if it (or one of its
        /// aliases) is a known widget. Returns false if nothing matches.
        /// </summary>
        bool TryShowWidget(string widgetNameOrAlias);
    }
}
