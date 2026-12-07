namespace Nova.Core
{
    /// <summary>
    /// Which of Nova's three voice/accent identities is currently
    /// selected. The geometric shape of Nova's central visual never
    /// changes between these — only its accent color does (see
    /// Nova.UI.Visual.ColorPalette). Lives in Core (not Configuration or
    /// UI) because both of those layers need it: VoiceConfig stores the
    /// selection, ParticleVolumeController renders it.
    /// </summary>
    public enum VoiceProfile
    {
        Maroon,
        Green,
        Gold
    }
}
