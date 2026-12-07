using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core
{
    /// <summary>
    /// Extended confirmation gate for autonomous tasks with risk levels.
    /// </summary>
    public interface IAutonomousConfirmationGate
    {
        Task<bool> RequestConfirmationAsync(
            string summary,
            string details,
            TaskRiskLevel riskLevel,
            Func<Task<WindowsActionResult>> action,
            CancellationToken ct = default);
    }

    /// <summary>
    /// Implementation of autonomous confirmation gate.
    /// </summary>
    public class AutonomousConfirmationGate : IAutonomousConfirmationGate
    {
        private readonly IConfirmationGate _baseGate;

        public AutonomousConfirmationGate(IConfirmationGate baseGate)
        {
            _baseGate = baseGate ?? throw new ArgumentNullException(nameof(baseGate));
        }

        public async Task<bool> RequestConfirmationAsync(
            string summary,
            string details,
            TaskRiskLevel riskLevel,
            Func<Task<WindowsActionResult>> action,
            CancellationToken ct = default)
        {
            // For low/medium risk, we can auto-approve based on configuration
            if (riskLevel <= TaskRiskLevel.Medium)
            {
                Logger.LogInfo($"Auto-approved {riskLevel} risk action: {summary}");
                return true;
            }

            // High risk requires explicit user confirmation
            var prompt = $"⚠️ HIGH RISK ACTION REQUIRES CONFIRMATION\n\n{summary}\n\nDetails: {details}\n\nReply 'yes' to proceed or 'no' to cancel.";
            
            // Use the base confirmation gate
            var result = _baseGate.RequestConfirmation(prompt, new Func<Task<WindowsActionResult>>(async () =>
            {
                try
                {
                    var result = await action();
                    return result;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "AutonomousConfirmationGate action");
                    return WindowsActionResult.Failed(ex.Message);
                }
            }));

            // The base gate returns a prompt string; we need to wait for user response
            // This is handled by the orchestrator's confirmation handling
            // For now, return false to require explicit user interaction
            return false;
        }
    }

    /// <summary>
    /// Risk levels for task steps.
    /// </summary>
    public enum TaskRiskLevel
    {
        Low = 0,
        Medium = 1,
        High = 2
    }
}