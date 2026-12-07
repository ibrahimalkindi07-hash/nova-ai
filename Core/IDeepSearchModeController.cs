namespace Nova.Core
{
    /// <summary>
    /// Toggles Deep Search Mode's visual state only (a stronger dark-red
    /// accent and slightly more active movement on the central form —
    /// see ParticleVolumeController.SetDeepSearchActive). This is
    /// deliberately visual-only: no actual research/search capability
    /// exists yet. Wiring a real Deep Search provider in later can call
    /// the same Enable/Disable without this contract changing.
    /// </summary>
    public interface IDeepSearchModeController
    {
        bool IsActive { get; }

        string Enable();

        string Disable();
    }
}
