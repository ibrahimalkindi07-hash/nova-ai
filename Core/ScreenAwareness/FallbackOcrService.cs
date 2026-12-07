using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core.ScreenAwareness
{
    public sealed class FallbackOcrService : IOcrService, IDisposable
    {
        public bool IsAvailable => false;
        public string DefaultLanguage => "eng";

        public IReadOnlyList<string> GetSupportedLanguages()
        {
            return new List<string> { "eng" };
        }

        public async Task<OcrResultCollection> RecognizeAsync(byte[] imageBytes, CancellationToken ct = default)
        {
            return await RecognizeAsync(imageBytes, DefaultLanguage, ct);
        }

        public async Task<OcrResultCollection> RecognizeAsync(byte[] imageBytes, string languageHint, CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            await Task.Delay(1, ct);
            sw.Stop();

            return new OcrResultCollection
            {
                Success = false,
                ErrorMessage = "OCR not available. Install Windows 10+ for built-in OCR or Tesseract.NET for cross-platform OCR.",
                ProcessingTime = sw.Elapsed
            };
        }

        public async Task<OcrResultCollection> RecognizeAsync(ScreenCaptureResult capture, CancellationToken ct = default)
        {
            if (!capture.Success || capture.ImageBytes == null || capture.ImageBytes.Length == 0)
            {
                return new OcrResultCollection { Success = false, ErrorMessage = "Invalid capture data" };
            }
            return await RecognizeAsync(capture.ImageBytes, DefaultLanguage, ct);
        }

        public void Dispose() { }
    }
}