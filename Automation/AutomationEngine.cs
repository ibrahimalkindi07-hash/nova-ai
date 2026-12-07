using System;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Automation
{
    /// <summary>
    /// Runs a WorkflowDefinition by feeding each step, one at a time,
    /// back through the same ILocalCommandHandler every single typed or
    /// spoken PC command already goes through (PcCommandHandler). This
    /// class never touches a process, a file, or the registry itself —
    /// it only sequences existing, already-safe commands, with a short
    /// pause between steps and a cancellation token an Emergency Stop
    /// can trigger. Nova only ever runs one workflow at a time.
    /// </summary>
    public class AutomationEngine : IAutomationEngine
    {
        private static readonly TimeSpan StepPause = TimeSpan.FromMilliseconds(400);

        private static readonly string[] WorkflowPrefixes =
        {
            "start ", "run workflow ", "run the workflow ", "begin workflow "
        };

        private static readonly string[] EmergencyStopPhrases =
        {
            "emergency stop", "stop everything", "cancel the workflow",
            "cancel workflow", "abort workflow", "stop the workflow"
        };

        private readonly WorkflowRegistry _registry;
        private readonly Func<string, Task<string>> _executeCommandAsync;

        private CancellationTokenSource? _cts;
        private Task? _runningTask;

        public AutomationEngine(WorkflowRegistry registry, Func<string, Task<string>> executeCommandAsync)
        {
            _registry = registry;
            _executeCommandAsync = executeCommandAsync;
        }

        public bool IsRunning => _runningTask != null && !_runningTask.IsCompleted;

        public Task<string> HandleAutomationRequestAsync(string userInput)
        {
            var text = (userInput ?? string.Empty).Trim();
            var lower = text.ToLowerInvariant();

            if (Array.IndexOf(EmergencyStopPhrases, lower) >= 0)
            {
                return Task.FromResult(EmergencyStop());
            }

            foreach (var prefix in WorkflowPrefixes)
            {
                if (lower.StartsWith(prefix, StringComparison.Ordinal))
                {
                    var name = text.Substring(prefix.Length).Trim();
                    return RunWorkflowAsync(name);
                }
            }

            Logger.LogInfo($"Recognized automation request (not yet actionable): \"{userInput}\"");
            return Task.FromResult("I recognized that as an automation request, but I couldn't tell which workflow.");
        }

        public string EmergencyStop()
        {
            if (!IsRunning)
            {
                return "Nothing is currently running.";
            }

            _cts?.Cancel();
            Logger.LogInfo("Emergency stop triggered.");
            return "Stopping current tasks now.";
        }

        public Task WaitForCurrentWorkflowToFinishAsync()
        {
            return _runningTask ?? Task.CompletedTask;
        }

        private Task<string> RunWorkflowAsync(string nameOrAlias)
        {
            if (string.IsNullOrWhiteSpace(nameOrAlias))
            {
                return Task.FromResult("Start what, exactly?");
            }

            var workflow = _registry.Find(nameOrAlias);
            if (workflow == null)
            {
                return Task.FromResult($"I don't have a workflow called \"{nameOrAlias}\".");
            }

            if (IsRunning)
            {
                return Task.FromResult("A workflow is already running. Say \"emergency stop\" first if you want to cancel it.");
            }

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _runningTask = ExecuteAsync(workflow, token);

            return Task.FromResult($"Starting the {workflow.Name} workflow.");
        }

        private async Task ExecuteAsync(WorkflowDefinition workflow, CancellationToken token)
        {
            Logger.LogInfo($"Workflow '{workflow.Name}' started ({workflow.Steps.Count} step(s)).");

            foreach (var step in workflow.Steps)
            {
                if (token.IsCancellationRequested)
                {
                    Logger.LogInfo($"Workflow '{workflow.Name}' stopped early.");
                    return;
                }

                try
                {
                    var result = await _executeCommandAsync(step);
                    Logger.LogInfo($"Workflow '{workflow.Name}' step \"{step}\" -> {result}");
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, $"Workflow '{workflow.Name}' step '{step}'");
                }

                try
                {
                    await Task.Delay(StepPause, token);
                }
                catch (TaskCanceledException)
                {
                    Logger.LogInfo($"Workflow '{workflow.Name}' stopped early.");
                    return;
                }
            }

            Logger.LogInfo($"Workflow '{workflow.Name}' finished.");
        }
    }
}
