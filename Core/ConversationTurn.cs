namespace Nova.Core
{
    /// <summary>
    /// One turn of short-term conversational context that the Orchestrator
    /// keeps for the current session and hands to whichever provider
    /// handles the next request, so replies stay coherent turn to turn.
    /// This is intentionally minimal and in-memory only — persistent,
    /// long-term memory is its own future module (Memory), not this.
    /// </summary>
    public class ConversationTurn
    {
        /// <summary>Either "user" or "nova".</summary>
        public string Role { get; }

        public string Text { get; }

        public ConversationTurn(string role, string text)
        {
            Role = role;
            Text = text;
        }
    }
}
