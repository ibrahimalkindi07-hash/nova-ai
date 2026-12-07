using System;
using System.Collections.Generic;
using System.Linq;
using Nova.Core;

namespace Nova.Automation
{
    /// <summary>
    /// Holds every known WorkflowDefinition, looked up by name or alias
    /// — the same pattern WidgetHost already uses for widget lookup.
    /// Adding a workflow later is one Register call at composition time;
    /// nothing here or in AutomationEngine needs to change.
    /// </summary>
    public class WorkflowRegistry
    {
        private readonly List<WorkflowDefinition> _workflows = new();

        public void Register(WorkflowDefinition workflow)
        {
            _workflows.Add(workflow);
        }

        public WorkflowDefinition? Find(string nameOrAlias)
        {
            var key = (nameOrAlias ?? string.Empty).Trim();
            if (key.Length == 0)
            {
                return null;
            }

            return _workflows.FirstOrDefault(w =>
                string.Equals(w.Name, key, StringComparison.OrdinalIgnoreCase) ||
                w.Aliases.Any(a => string.Equals(a, key, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
