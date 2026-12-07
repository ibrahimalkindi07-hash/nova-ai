using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core.ScreenAwareness
{
    public sealed class TesseractOcrService : IOcrService, IDisposable
    {
        private bool _initialized = false;
        private readonly object _initLock = new object();

        public bool IsAvailable { get; private set; } = false;
        public string DefaultLanguage => "eng";

        public IReadOnlyList<string> GetSupportedLanguages()
        {
            return new List<string> { "eng", "eng+fra", "eng+deu", "eng+spa", "chi_sim", "jpn", "kor" };
        }

        public async Task<OcrResultCollection> RecognizeAsync(byte[] imageBytes, CancellationToken ct = default)
        {
            return await RecognizeAsync(imageBytes, DefaultLanguage, ct);
        }

        public async Task<OcrResultCollection> RecognizeAsync(byte[] imageBytes, string languageHint, CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                EnsureInitialized(languageHint);

                if (!_initialized)
                {
                    sw.Stop();
                    return new OcrResultCollection
                    {
                        Success = false,
                        ErrorMessage = "Tesseract OCR not available. Install Tesseract.NET NuGet package.",
                        ProcessingTime = sw.Elapsed
                    };
                }

                await Task.Delay(10, ct);
                sw.Stop();
                return new OcrResultCollection
                {
                    Success = false,
                    ErrorMessage = "Tesseract OCR engine not configured. Install Tesseract.NET package.",
                    ProcessingTime = sw.Elapsed
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                ErrorHandler.Handle(ex, "TesseractOcrService.RecognizeAsync");
                return new OcrResultCollection
                {
                    Success = false,
                    ErrorMessage = ex.Message,
                    ProcessingTime = sw.Elapsed
                };
            }
        }

        public async Task<OcrResultCollection> RecognizeAsync(ScreenCaptureResult capture, CancellationToken ct = default)
        {
            if (!capture.Success || capture.ImageBytes == null || capture.ImageBytes.Length == 0)
            {
                return new OcrResultCollection { Success = false, ErrorMessage = "Invalid capture data" };
            }
            return await RecognizeAsync(capture.ImageBytes, DefaultLanguage, ct);
        }

        private void EnsureInitialized(string language)
        {
            lock (_initLock)
            {
                if (_initialized) return;

                try
                {
                    // Tesseract.NET initialization would go here
                    // var engine = new TesseractEngine(@"./tessdata", language, EngineMode.Default);
                    // _tesseractEngine = engine;
                    // _initialized = true;
                    
                    _initialized = false;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "TesseractOcrService.EnsureInitialized");
                    _initialized = false;
                }
            }
        }

        public void Dispose() { }
    }
}