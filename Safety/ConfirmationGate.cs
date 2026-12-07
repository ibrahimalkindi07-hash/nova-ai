using System;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Safety
{
    /// <summary>
    /// Default IConfirmationGate. Holds at most one pending confirmation
    /// at a time and requires an explicit, unambiguous "yes" before
    /// running it. Anything else — an outright "no", an unrelated new
    /// message, or simply waiting too long — cancels the pending action
    /// instead of running it. That asymmetry is intentional: staying
    /// safe by default matters more than being convenient, and it's the
    /// whole point of this class existing (see Prompt 10.1B: "must never
    /// execute accidentally because of ambiguous natural-language input").
    /// </summary>
    public class ConfirmationGate : IConfirmationGate
    {
        private static readonly TimeSpan ConfirmationWindow = TimeSpan.FromSeconds(45);

        private static readonly string[] AffirmativePhrases =
        {
            "yes", "yes do it", "yes please", "confirm", "confirmed",
            "go ahead", "do it", "proceed", "yep", "yeah", "sure"
        };

        private static readonly string[] NegativePhrases =
        {
            "no", "cancel", "stop", "don't", "do not", "never mind", "nevermind"
        };

        private string? _actionSummary;
        private Func<Task<WindowsActionResult>>? _pendingAction;
        private DateTime _expiresAtUtc;

        public string RequestConfirmation(string actionSummary, Func<Task<WindowsActionResult>> pendingAction)
        {
            _actionSummary = actionSummary;
            _pendingAction = pendingAction;
            _expiresAtUtc = DateTime.UtcNow.Add(ConfirmationWindow);

            Logger.LogInfo($"Confirmation requested: {actionSummary}");
            return $"Are you sure you want to {actionSummary}? Say \"yes\" to confirm.";
        }

        public async Task<(bool Handled, string? ResultMessage)> TryResolveAsync(string userInput)
        {
            if (_pendingAction == null)
            {
                return (false, null);
            }

            if (DateTime.UtcNow > _expiresAtUtc)
            {
                Logger.LogInfo($"Confirmation for \"{_actionSummary}\" expired without a response.");
                Clear();
                return (false, null);
            }

            var text = (userInput ?? string.Empty).Trim().ToLowerInvariant().TrimEnd('.', '!');

            if (Array.IndexOf(AffirmativePhrases, text) >= 0)
            {
                var action = _pendingAction;
                var summary = _actionSummary;
                Clear();

                try
                {
                    var result = await action();
                    return (true, result.Message);
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, $"Executing confirmed action '{summary}'");
                    return (true, $"Something went wrong while trying to {summary}.");
                }
            }

            if (Array.IndexOf(NegativePhrases, text) >= 0)
            {
                var summary = _actionSummary;
                Clear();
                return (true, $"Okay, I won't {summary}.");
            }

            // Anything else is not a clear answer. Cancel rather than
            // risk misreading an unrelated later message as a "yes",
            // and let that input fall through to normal handling.
            Logger.LogInfo($"Confirmation for \"{_actionSummary}\" cancelled by an unrelated reply.");
            Clear();
            return (false, null);
        }

        private void Clear()
        {
            _actionSummary = null;
            _pendingAction = null;
        }
    }
}
