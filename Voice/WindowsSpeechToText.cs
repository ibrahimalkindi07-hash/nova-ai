using System;
using System.Globalization;
using System.Speech.Recognition;
using Nova.Core;

namespace Nova.Voice
{
    /// <summary>
    /// Offline speech-to-text using Windows' built-in speech recognition.
    /// No API key or internet connection required. Swappable later for
    /// a cloud provider through the ISpeechToText contract.
    /// Also supports switching to a wake-word-only grammar, so Nova can
    /// listen for just "Wake up Nova" while asleep instead of trying to
    /// transcribe everything.
    /// </summary>
    public class WindowsSpeechToText : ISpeechToText, IDisposable
    {
        private readonly SpeechRecognitionEngine _recognizer;
        private bool _isListening;

        public event EventHandler? SpeechDetected;
        public event EventHandler<string>? SpeechRecognized;
        public event EventHandler? ListeningStarted;
        public event EventHandler? ListeningStopped;

        public WindowsSpeechToText(string language = "en-US")
        {
            _recognizer = new SpeechRecognitionEngine(new CultureInfo(language));
            _recognizer.SetInputToDefaultAudioDevice();

            _recognizer.SpeechDetected += (sender, e) => SpeechDetected?.Invoke(this, EventArgs.Empty);
            _recognizer.SpeechRecognized += OnSpeechRecognized;

            UseFreeFormRecognition();
        }

        public void UseFreeFormRecognition()
        {
            _recognizer.UnloadAllGrammars();
            _recognizer.LoadGrammar(new DictationGrammar());
        }

        public void UseWakeWordOnly(string wakePhrase)
        {
            _recognizer.UnloadAllGrammars();
            var builder = new GrammarBuilder(wakePhrase);
            _recognizer.LoadGrammar(new Grammar(builder));
        }

        public void StartListening()
        {
            if (_isListening)
            {
                return;
            }

            _recognizer.RecognizeAsync(RecognizeMode.Multiple);
            _isListening = true;
            ListeningStarted?.Invoke(this, EventArgs.Empty);
        }

        public void StopListening()
        {
            if (!_isListening)
            {
                return;
            }

            _recognizer.RecognizeAsyncStop();
            _isListening = false;
            ListeningStopped?.Invoke(this, EventArgs.Empty);
        }

        private void OnSpeechRecognized(object? sender, SpeechRecognizedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(e.Result?.Text))
            {
                SpeechRecognized?.Invoke(this, e.Result.Text);
            }
        }

        public void Dispose()
        {
            StopListening();
            _recognizer.Dispose();
        }
    }
}
