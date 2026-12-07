namespace Nova.Core
{
    /// <summary>
    /// Represents Nova's current state. The orb and particles react to this.
    /// Sleep/Active/Thinking are set directly; Listening/Speaking are driven
    /// by the voice system once it's running.
    /// </summary>
    public enum NovaState
    {
        Idle,
        Sleep,
        Active,
        Thinking,
        Listening,
        Speaking
    }
}
