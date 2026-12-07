namespace Nova.Core
{
    /// <summary>
    /// Contract for classifying a user request into an
    /// <see cref="IntentAnalysis"/> so the Orchestrator knows both how
    /// to route it (the <see cref="IntentCategory"/>) and which model
    /// capabilities the request needs (the required
    /// <see cref="ModelCapability"/> flags). Swappable later for a
    /// smarter (e.g. model-based) classifier without changing the
    /// Orchestrator or any provider.
    /// </summary>
    public interface IIntentClassifier
    {
        IntentAnalysis Classify(string userInput);
    }
}
