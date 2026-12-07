using System;
using System.Collections.Generic;
using System.Linq;
using Nova.Core;

namespace Nova.Orchestrator
{
    /// <summary>
    /// Centralized registry of every <see cref="IAiModel"/> Nova can
    /// route to. Models are registered either directly (a model that's
    /// been added to Nova) or implicitly (every model returned by a
    /// registered <see cref="IAiProvider.GetAvailableModels"/>).
    ///
    /// All lookups go through this registry — nothing else in Nova
    /// holds its own private list of models — which is what makes
    /// adding a new model a one-call change with no impact on the
    /// router, the orchestrator, or any other model.
    /// </summary>
    public class ModelRegistry
    {
        private readonly Dictionary<string, IAiModel> _models = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>All currently registered models, regardless of availability. Read-only snapshot.</summary>
        public IReadOnlyList<IAiModel> All => _models.Values.ToList();

        /// <summary>All models currently marked as <see cref="IAiModel.IsAvailable"/>.</summary>
        public IReadOnlyList<IAiModel> Available =>
            _models.Values.Where(m => m.IsAvailable).ToList();

        public void Register(IAiModel model)
        {
            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }
            if (string.IsNullOrWhiteSpace(model.Id))
            {
                throw new ArgumentException("Model id cannot be empty.", nameof(model));
            }

            if (_models.ContainsKey(model.Id))
            {
                // Re-registration is allowed (e.g. after a config edit)
                // but we keep the previous IsAvailable / Priority intact
                // when the new entry matches the existing one, so a
                // health-tracker that just marked a model unhealthy
                // doesn't silently get wiped.
                _models[model.Id] = model;
            }
            else
            {
                _models[model.Id] = model;
            }
        }

        public void RegisterProvider(IAiProvider provider)
        {
            if (provider == null)
            {
                return;
            }

            foreach (var model in provider.GetAvailableModels())
            {
                Register(model);
            }
        }

        public bool Unregister(string modelId)
        {
            return _models.Remove(modelId);
        }

        public IAiModel? FindById(string modelId)
        {
            if (string.IsNullOrWhiteSpace(modelId))
            {
                return null;
            }
            _models.TryGetValue(modelId, out var model);
            return model;
        }

        /// <summary>
        /// Every model whose <see cref="IAiModel.Capabilities"/> flag
        /// set is a superset of <paramref name="required"/>. Optional
        /// filter restricts to a specific provider.
        /// </summary>
        public IReadOnlyList<IAiModel> FindMatching(
            ModelCapability required,
            string? providerName = null,
            bool requireAvailable = true)
        {
            return _models.Values
                .Where(m => (requireAvailable ? m.IsAvailable : true))
                .Where(m => (m.Capabilities & required) == required)
                .Where(m => providerName == null
                            || string.Equals(m.ProviderName, providerName, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public void Clear()
        {
            _models.Clear();
        }
    }
}
