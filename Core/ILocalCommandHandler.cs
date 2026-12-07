using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Contract for requests Nova handles itself rather than routing to
    /// an external AI provider — PC/OS-level commands today. Automation,
    /// Windows Control, and Browser are expected to be what an
    /// implementation of this actually calls into, once those modules exist.
    /// </summary>
    public interface ILocalCommandHandler
    {
        Task<string> HandleAsync(string userInput);
    }
}
