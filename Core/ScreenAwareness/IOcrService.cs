using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core.ScreenAwareness
{
    public sealed class OcrResult
    {
        public string Text { get; set; } = string.Empty;
        public Rectangle Bounds { get; set; }
        public float Confidence { get; set; }
        public string Language { get; set; } = string.Empty;
    }

    public sealed class OcrResultCollection
    {
        public IReadOnlyList<OcrResult> Regions { get; set; } = Array.Empty<OcrResult>();
        public string FullText { get; set; } = string.Empty;
        public string DetectedLanguage { get; set; } = string.Empty;
        public TimeSpan ProcessingTime { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public interface IOcrService : IDisposable
    {
        Task<OcrResultCollection> RecognizeAsync(byte[] imageBytes, CancellationToken ct = default);
        Task<OcrResultCollection> RecognizeAsync(byte[] imageBytes, string languageHint, CancellationToken ct = default);
        Task<OcrResultCollection> RecognizeAsync(ScreenCaptureResult capture, CancellationToken ct = default);
        IReadOnlyList<string> GetSupportedLanguages();
        string DefaultLanguage { get; }
        bool IsAvailable { get; }
    }
}