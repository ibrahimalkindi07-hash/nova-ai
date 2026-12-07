using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Contract for one Windows-control capability (open an app, search
    /// files, ...). Mirrors IAiProvider's shape deliberately: one handler
    /// per action type, registered in one place (WindowsCommandRegistry),
    /// so a future capability is a new class plus one registration line
    /// — nothing existing has to change.
    ///
    /// Each handler parses its own argumentText, since different actions
    /// need different shapes (an app name vs. a search query vs. a
    /// "X to Y" rename/copy pair) — there's no shared schema to fight.
    /// </summary>
    public interface IWindowsCommandHandler
    {
        WindowsActionType ActionType { get; }

        /// <summary>
        /// True for a handler whose action is sensitive or destructive
        /// enough that it must go through IConfirmationGate before it
        /// runs. Defaults to false (a default interface member) so every
        /// existing handler is unaffected and only needs to opt in.
        /// </summary>
        bool RequiresConfirmation => false;

        Task<WindowsActionResult> ExecuteAsync(string argumentText);
    }
}
