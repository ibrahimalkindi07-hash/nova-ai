using System;

namespace Nova.Core
{
    /// <summary>
    /// Contract for converting spoken audio into text.
    /// Lets Nova swap speech-to-text providers (offline Windows
    /// recognition today, a cloud provider later) without changing
    /// anything else in the voice pipeline.
    /// </summary>
    public interface ISpeechToText
    {
        /// <summary>
        /// Raised as soon as incoming audio looks like speech, before
        /// recognition finishes. Used to support interrupting Nova's
        /// own speech the moment the person starts talking.
        /// </summary>
        event EventHandler? SpeechDetected;

        /// <summary>Raised once a phrase has been fully recognized.</summary>
        event EventHandler<string>? SpeechRecognized;

        event EventHandler? ListeningStarted;
        event EventHandler? ListeningStopped;

        void StartListening();
        void StopListening();

        /// <summary>Switches to free-form recognition for natural conversation.</summary>
        void UseFreeFormRecognition();

        /// <summary>Switches to a constrained grammar that only recognizes the given wake phrase.</summary>
        void UseWakeWordOnly(string wakePhrase);
    }
}
