using Nova.Core;

namespace Nova.UI.Visual
{
    /// <summary>Default IDeepSearchModeController — just flips ParticleVolumeController's overlay on/off.</summary>
    public class DeepSearchModeController : IDeepSearchModeController
    {
        private readonly ParticleVolumeController _volume;

        public DeepSearchModeController(ParticleVolumeController volume)
        {
            _volume = volume;
        }

        public bool IsActive { get; private set; }

        public string Enable()
        {
            if (IsActive)
            {
                return "Deep Search is already on.";
            }

            IsActive = true;
            _volume.SetDeepSearchActive(true);
            return "Deep Search Mode on.";
        }

        public string Disable()
        {
            if (!IsActive)
            {
                return "Deep Search is already off.";
            }

            IsActive = false;
            _volume.SetDeepSearchActive(false);
            return "Deep Search Mode off.";
        }
    }
}
