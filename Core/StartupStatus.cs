namespace Nova.Core
{
    /// <summary>
    /// The status of a single Nova subsystem at startup. Anything
    /// marked <see cref="Failed"/> is something the user needs to know
    /// about (or that genuinely blocks the feature it backs); anything
    /// marked <see cref="Optional"/> or <see cref="Unavailable"/> is
    /// expected to be off on at least some machines and shouldn't
    /// block the rest of Nova from running.
    /// </summary>
    public enum StartupStatus
    {
        /// <summary>Initialized successfully.</summary>
        Ready,

        /// <summary>Not configured, or a known optional feature the user hasn't turned on. Not an error.</summary>
        Unavailable,

        /// <summary>Optional feature the user has enabled that couldn't load. Logged but doesn't block boot.</summary>
        Optional,

        /// <summary>Something Nova needs didn't initialize. Logged loudly; the user should see it.</summary>
        Failed
    }
}
