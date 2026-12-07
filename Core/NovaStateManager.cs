using System;

namespace Nova.Core
{
    /// <summary>
    /// Single source of truth for Nova's current state.
    /// The orb and particle systems subscribe to StateChanged so they can
    /// react without knowing about each other or about whatever module
    /// eventually calls SetState (voice, AI, automation, etc.).
    /// </summary>
    public static class NovaStateManager
    {
        public static NovaState CurrentState { get; private set; } = NovaState.Active;

        public static event Action<NovaState>? StateChanged;

        public static void SetState(NovaState newState)
        {
            if (newState == CurrentState)
            {
                return;
            }

            CurrentState = newState;
            StateChanged?.Invoke(newState);
        }
    }
}
