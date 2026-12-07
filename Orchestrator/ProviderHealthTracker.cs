using System;
using System.Collections.Concurrent;
using System.Threading;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Orchestrator
{
    /// <summary>
    /// Per-model health tracking. After repeated failures the tracker
    /// flips a model's <see cref="IAiModel.IsAvailable"/> to false so
    /// the router skips it for a while; after a recovery window the
    /// model is auto-restored so a transient blip doesn't permanently
    /// take a model out of rotation.
    ///
    /// This is the part of the router that implements "if the selected
    /// model/provider fails, mark it unhealthy and try the next best"
    /// from the design — the actual "try the next best" loop lives in
    /// <see cref="AiRouter"/>; this class just owns the per-model
    /// health state and exposes the Mark / IsHealthy / Restore hooks.
    /// </summary>
    public class ProviderHealthTracker
    {
        // A real Windows client can have a multi-second tail latency on
        // an API call before it gives up; the threshold is the number
        // of consecutive failures required before a model is marked
        // unhealthy. Lower → more aggressive failover, higher → fewer
        // false positives. 3 is a deliberately conservative middle
        // ground: a one-off hiccup doesn't take a model out, but a
        // genuine outage does.
        private const int FailureThreshold = 3;

        // How long an unhealthy model stays sidelined before the
        // tracker starts letting it through again. Short enough that
        // a real recovery is felt quickly, long enough that a still-
        // broken model doesn't immediately drain more requests.
        private static readonly TimeSpan RecoveryWindow = TimeSpan.FromMinutes(2);

        private readonly ConcurrentDictionary<string, ModelHealthState> _states = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Returns true if the given model is currently considered
        /// healthy enough to receive requests. Always true for models
        /// the tracker has never seen (no recorded failures ⇒ healthy
        /// by default).
        /// </summary>
        public bool IsHealthy(IAiModel model)
        {
            if (model == null)
            {
                return false;
            }
            if (!model.IsAvailable)
            {
                // An explicitly-disabled model (e.g. the user turned it
                // off) is unhealthy regardless of tracked state — the
                // flag is a hard override, not a hint.
                return false;
            }
            if (!_states.TryGetValue(model.Id, out var state))
            {
                return true;
            }
            if (state.UnhealthyUntilUtc == null)
            {
                return true;
            }
            if (DateTime.UtcNow >= state.UnhealthyUntilUtc)
            {
                // Recovery window elapsed — restore the model in
                // place so the registry reflects the same state the
                // router sees.
                state.UnhealthyUntilUtc = null;
                state.ConsecutiveFailures = 0;
                model.IsAvailable = true;
                Logger.LogInfo($"[health] model '{model.Id}' recovered; re-entering rotation.");
                return true;
            }
            return false;
        }

        /// <summary>
        /// Records a successful call to the model. Any prior failure
        /// streak is cleared and the model is guaranteed healthy.
        /// </summary>
        public void RecordSuccess(IAiModel model)
        {
            if (model == null)
            {
                return;
            }
            var state = _states.GetOrAdd(model.Id, _ => new ModelHealthState());
            state.ConsecutiveFailures = 0;
            state.UnhealthyUntilUtc = null;
            model.IsAvailable = true;
        }

        /// <summary>
        /// Records a failed call to the model. After enough consecutive
        /// failures the model is marked unhealthy for the recovery
        /// window and the router will skip it.
        /// </summary>
        /// <returns>
        /// True if this call caused the model to be marked unhealthy
        /// (caller can log it more loudly if so), false if it was just
        /// another strike on an already-struggling model.
        /// </returns>
        public bool RecordFailure(IAiModel model, Exception? cause = null)
        {
            if (model == null)
            {
                return false;
            }
            var state = _states.GetOrAdd(model.Id, _ => new ModelHealthState());
            state.ConsecutiveFailures++;
            state.UnhealthyUntilUtc = null;

            if (state.ConsecutiveFailures >= FailureThreshold)
            {
                state.UnhealthyUntilUtc = DateTime.UtcNow.Add(RecoveryWindow);
                model.IsAvailable = false;
                var reason = cause == null ? "unspecified error" : cause.GetType().Name;
                Logger.LogWarning(
                    $"[health] model '{model.Id}' marked unhealthy after " +
                    $"{state.ConsecutiveFailures} consecutive failures ({reason}); " +
                    $"will retry after {RecoveryWindow.TotalSeconds:0}s.");
                return true;
            }

            Logger.LogInfo(
                $"[health] model '{model.Id}' failure {state.ConsecutiveFailures}/{FailureThreshold}.");
            return false;
        }

        /// <summary>
        /// Wipes all tracked state — used at startup so a previous
        /// run's failures don't leak into the current session.
        /// </summary>
        public void Reset()
        {
            _states.Clear();
        }

        private class ModelHealthState
        {
            public int ConsecutiveFailures;
            public DateTime? UnhealthyUntilUtc;
        }
    }
}
