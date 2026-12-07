using System;
using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Contract for converting text into spoken audio.
    /// Lets Nova swap text-to-speech providers (ElevenLabs today,
    /// another provider later) without changing anything else in the
    /// voice pipeline.
    /// </summary>
    public interface ITextToSpeech
    {
        event EventHandler? SpeechStarted;
        event EventHandler? SpeechFinished;

        /// <summary>
        /// Raised repeatedly while speech is playing back, with a
        /// normalized 0.0–1.0 volume level. Used to drive the voice
        /// visualizer. Implementations that can't measure this should
        /// simply never raise it.
        /// </summary>
        event EventHandler<double>? AmplitudeChanged;

        Task SpeakAsync(string text);

        /// <summary>Immediately stops any speech currently playing. Supports interruption.</summary>
        void Stop();
    }
}
