using System;
using NAudio.Wave;

namespace Nova.Voice
{
    /// <summary>
    /// Captures raw audio from the default microphone using NAudio.
    /// This is a standalone capture module, ready for future direct use
    /// (e.g. input level metering, or a cloud speech-to-text provider that
    /// needs raw streamed audio). It is not currently fed into
    /// WindowsSpeechToText, which manages its own microphone access
    /// internally for offline recognition.
    /// </summary>
    public class MicrophoneInput : IDisposable
    {
        // Quiet speech typically sits well below full scale, so the raw
        // RMS is boosted to keep the visualizer visually responsive.
        private const double AmplitudeGain = 5.0;

        private readonly WaveInEvent _waveIn;
        private bool _isCapturing;

        public event EventHandler<WaveInEventArgs>? DataAvailable;

        /// <summary>
        /// Raised for every captured buffer with a normalized 0.0–1.0
        /// volume level (RMS of the buffer, gain-boosted and clamped).
        /// Used to drive the voice visualizer while listening.
        /// </summary>
        public event EventHandler<double>? AmplitudeChanged;

        public MicrophoneInput()
        {
            _waveIn = new WaveInEvent
            {
                WaveFormat = new WaveFormat(16000, 16, 1) // 16kHz mono, standard for speech
            };

            _waveIn.DataAvailable += OnDataAvailable;
        }

        private void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            DataAvailable?.Invoke(this, e);

            var sampleCount = e.BytesRecorded / 2;
            if (sampleCount <= 0)
            {
                return;
            }

            double sumSquares = 0;
            for (int i = 0; i < sampleCount; i++)
            {
                var sample = BitConverter.ToInt16(e.Buffer, i * 2);
                var normalized = sample / 32768.0;
                sumSquares += normalized * normalized;
            }

            var rms = Math.Sqrt(sumSquares / sampleCount);
            AmplitudeChanged?.Invoke(this, Math.Clamp(rms * AmplitudeGain, 0.0, 1.0));
        }

        public void Start()
        {
            if (_isCapturing)
            {
                return;
            }

            _waveIn.StartRecording();
            _isCapturing = true;
        }

        public void Stop()
        {
            if (!_isCapturing)
            {
                return;
            }

            _waveIn.StopRecording();
            _isCapturing = false;
        }

        public void Dispose()
        {
            Stop();
            _waveIn.Dispose();
        }
    }
}
