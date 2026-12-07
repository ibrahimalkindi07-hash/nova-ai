using System;
using Nova.Core;

namespace Nova.Voice
{
    /// <summary>
    /// Coordinates the voice pipeline into a natural back-and-forth:
    /// listens for the wake word while asleep, switches to free-form
    /// conversation once awake, interrupts Nova's own speech the moment
    /// the person starts talking, and reflects all of this through
    /// NovaStateManager so the orb and particles react automatically.
    ///
    /// This class holds no reference to the Orchestrator or any AI
    /// provider — it only fires UserSpeechRecognized and stays in
    /// Thinking until whoever is subscribed (MainWindow, wiring in the
    /// Orchestrator) either speaks a reply through ITextToSpeech (which
    /// carries Nova from Thinking to Speaking to Listening
    /// automatically) or returns it to Listening itself.
    /// </summary>
    public class ConversationManager
    {
        private readonly ISpeechToText _speechToText;
        private readonly ITextToSpeech _textToSpeech;
        private readonly string _wakeWord;

        private bool _isAwake;

        public event EventHandler<string>? UserSpeechRecognized;

        public ConversationManager(ISpeechToText speechToText, ITextToSpeech textToSpeech, string wakeWord)
        {
            _speechToText = speechToText;
            _textToSpeech = textToSpeech;
            _wakeWord = string.IsNullOrWhiteSpace(wakeWord) ? "Wake up Nova" : wakeWord;

            _speechToText.SpeechDetected += OnSpeechDetected;
            _speechToText.SpeechRecognized += OnSpeechRecognized;

            _textToSpeech.SpeechStarted += (s, e) => NovaStateManager.SetState(NovaState.Speaking);
            _textToSpeech.SpeechFinished += (s, e) => NovaStateManager.SetState(NovaState.Listening);

            NovaStateManager.StateChanged += OnNovaStateChanged;
        }

        public void Start()
        {
            _isAwake = NovaStateManager.CurrentState != NovaState.Sleep;
            ApplyGrammarForCurrentMode();
            _speechToText.StartListening();

            NovaStateManager.SetState(_isAwake ? NovaState.Listening : NovaState.Sleep);
        }

        public void Stop()
        {
            _speechToText.StopListening();
        }

        private void ApplyGrammarForCurrentMode()
        {
            if (_isAwake)
            {
                _speechToText.UseFreeFormRecognition();
            }
            else
            {
                _speechToText.UseWakeWordOnly(_wakeWord);
            }
        }

        private void OnNovaStateChanged(NovaState newState)
        {
            if (newState == NovaState.Sleep && _isAwake)
            {
                _isAwake = false;
                ApplyGrammarForCurrentMode();
            }
        }

        private void OnSpeechDetected(object? sender, EventArgs e)
        {
            // Interruption support: stop Nova's own speech the moment
            // the person starts talking, instead of waiting for full
            // recognition to complete.
            if (NovaStateManager.CurrentState == NovaState.Speaking)
            {
                _textToSpeech.Stop();
            }
        }

        private void OnSpeechRecognized(object? sender, string text)
        {
            if (!_isAwake)
            {
                // Under the wake-word-only grammar, the only thing that can
                // be recognized is the wake phrase itself.
                _isAwake = true;
                ApplyGrammarForCurrentMode();
                NovaStateManager.SetState(NovaState.Listening);
                return;
            }

            if (UserSpeechRecognized == null)
            {
                // Nothing is listening for recognized speech (e.g. the
                // Orchestrator isn't wired up), so there's nothing to
                // think about — stay in Listening.
                return;
            }

            NovaStateManager.SetState(NovaState.Thinking);
            UserSpeechRecognized.Invoke(this, text);
        }
    }
}
