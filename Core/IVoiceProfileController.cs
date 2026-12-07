namespace Nova.Core
{
    /// <summary>
    /// Switches which of Nova's three voice/color identities is
    /// currently active — the counterpart to VoiceConfig.SelectedProfile
    /// (the startup default) for runtime switching via a spoken/typed
    /// command. The visual result (which orb comes to the front) is
    /// handled entirely in the UI layer; this is just the seam
    /// PcCommandHandler calls through, same pattern as
    /// ISessionController/IDeepSearchModeController.
    /// </summary>
    public interface IVoiceProfileController
    {
        VoiceProfile CurrentProfile { get; }

        string SelectVoice(VoiceProfile profile);
    }
}
