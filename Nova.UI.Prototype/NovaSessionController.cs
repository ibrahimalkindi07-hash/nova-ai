using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Nova.Core;
using Nova.UI.Widgets;
using Nova.Utilities;

namespace Nova.UI
{
    /// <summary>
    /// Default ISessionController. Lives in UI because Sleep/Wake need
    /// to show and hide widgets (WidgetHost) and Shutdown needs to close
    /// the WPF Application — neither of those belongs in Core or
    /// Orchestrator. StateTransitionController already plays the actual
    /// Sleep/Wake Up visual sequences off NovaStateManager.StateChanged;
    /// this class only decides *when* those states change and handles
    /// the parts StateTransitionController doesn't (widgets, shutdown).
    /// </summary>
    public class NovaSessionController : ISessionController
    {
        private readonly WidgetHost _widgetHost;
        private readonly IAutomationEngine _automationEngine;
        private readonly Application _application;
        private readonly IShutdownVisual? _shutdownVisual;

        public NovaSessionController(
            WidgetHost widgetHost,
            IAutomationEngine automationEngine,
            Application application,
            IShutdownVisual? shutdownVisual = null)
        {
            _widgetHost = widgetHost;
            _automationEngine = automationEngine;
            _application = application;
            _shutdownVisual = shutdownVisual;
        }

        public async Task<string> SleepAsync()
        {
            if (NovaStateManager.CurrentState == NovaState.Sleep)
            {
                return "I'm already asleep.";
            }

            if (_automationEngine.IsRunning)
            {
                Logger.LogInfo("Sleep requested while a workflow is running; letting it finish first.");
                await _automationEngine.WaitForCurrentWorkflowToFinishAsync();
            }

            _widgetHost.HideAllWidgets();
            NovaStateManager.SetState(NovaState.Sleep);
            Logger.LogInfo("Nova is going to sleep.");
            return "Going to sleep.";
        }

        public Task<string> WakeAsync()
        {
            if (NovaStateManager.CurrentState != NovaState.Sleep)
            {
                return Task.FromResult("I'm already awake.");
            }

            NovaStateManager.SetState(NovaState.Active);
            _widgetHost.ShowAllWidgets();
            Logger.LogInfo("Nova woke up.");
            return Task.FromResult("I'm awake.");
        }

        public async Task<string> ShutdownAsync()
        {
            Logger.LogInfo("Shutting down.");

            if (_shutdownVisual != null)
            {
                try
                {
                    // Lets the controlled visual shutdown sequence (particles
                    // contract and fade) play out before the window actually
                    // closes, instead of just snapping to black.
                    await _shutdownVisual.PlayShutdownSequenceAsync();
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "Shutdown visual sequence");
                }
            }

            // Deferred so the reply below actually reaches the user
            // (voice/Chat Bar) before the window closes — the discard
            // makes that fire-and-forget intentional to the compiler
            // (avoids CS4014) rather than looking like a missed await.
            _ = _application.Dispatcher.InvokeAsync(() => _application.Shutdown(), DispatcherPriority.Background);

            return "Shutting down. Goodbye for now.";
        }
    }
}
