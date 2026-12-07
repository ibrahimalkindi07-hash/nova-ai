using Nova.Core;
using Nova.Core.Agent;
using Nova.UI.Visual;

namespace Nova.UI
{
    /// <summary>
    /// Forwards <see cref="NovaStateManager.StateChanged"/> events to
    /// the particle volume and the voice visualizer. Both smooth
    /// their own targets internally, so a plain forward is enough
    /// for a coherent, non-jarring transition.
    ///
    /// The agent's <see cref="AgentPhase"/> is forwarded separately
    /// by <see cref="SetAgentPhase"/> — the orb's per-segment
    /// behaviour depends on it, not on the basic NovaState.
    /// </summary>
    public class StateTransitionController
    {
        private readonly ParticleVolumeController _volume;
        private readonly VoiceVisualizer _voiceVisualizer;

        public StateTransitionController(ParticleVolumeController volume, VoiceVisualizer voiceVisualizer)
        {
            _volume = volume;
            _voiceVisualizer = voiceVisualizer;
            NovaStateManager.StateChanged += OnStateChanged;
        }

        private void OnStateChanged(NovaState newState)
        {
            _volume.SetTargetState(newState);
            _voiceVisualizer.SetTargetState(newState);
        }

        public void SetAgentPhase(AgentPhase phase)
        {
            _volume.SetTargetAgentPhase(phase);
        }
    }
}
