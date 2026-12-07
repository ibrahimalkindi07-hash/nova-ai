using System.Collections.Generic;

namespace Nova.Core
{
    /// <summary>
    /// A named, reusable sequence of steps for the automation engine.
    /// Each step is plain natural language fed straight back through
    /// Nova's own local command handler (ILocalCommandHandler) — a
    /// workflow is just "run these existing, already-supported commands,
    /// in order," never a separate execution path of its own. That's
    /// what keeps this safe: a workflow can only ever do what a person
    /// typing the same commands one at a time could already do.
    /// </summary>
    public class WorkflowDefinition
    {
        public string Name { get; }
        public IReadOnlyList<string> Aliases { get; }
        public IReadOnlyList<string> Steps { get; }

        public WorkflowDefinition(string name, IReadOnlyList<string> aliases, IReadOnlyList<string> steps)
        {
            Name = name;
            Aliases = aliases;
            Steps = steps;
        }
    }
}
