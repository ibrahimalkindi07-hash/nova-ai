using System;
using System.Collections.Generic;
using Nova.Core.ScreenAwareness;

namespace Nova.Core.ScreenAwareness
{
    public sealed class ScreenAwarenessManager : IScreenAwarenessManager, IDisposable
    {
        private readonly IScreenCaptureService _captureService;
        private readonly IOcrService _ocrService;
        private readonly IScreenAnalysisService _analysisService;
        private readonly ScreenAwarenessConfig _config = new ScreenAwarenessConfig();
        private ScreenContext? _currentContext;
        private bool _disposed = false;

        public ScreenAwarenessManager(
            IScreenCaptureService captureService,
            IOcrService ocrService,
            IScreenAnalysisService analysisService)
        {
            _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
            _ocrService = ocrService ?? throw new ArgumentNullException(nameof(ocrService));
            _analysisService = analysisService ?? throw new ArgumentNullException(nameof(analysisService));
        }

        public ScreenAwarenessConfig Config => _config;
        public bool IsEnabled => _config.Enabled;

        public void SetEnabled(bool enabled)
        {
            _config.Enabled = enabled;
        }

        public void UpdateConfig(Action<ScreenAwarenessConfig> update)
        {
            update?.Invoke(_config);
        }

        public ScreenContext? CurrentContext => _currentContext;

        public ScreenContext? GetContext(Guid id)
        {
            return _currentContext?.Id == id ? _currentContext : null;
        }

        public void ClearContext()
        {
            _currentContext = null;
        }

        public async Task<ScreenContext> CaptureAndAnalyzeAsync(string userQuestion, int? monitorIndex = null, CancellationToken ct = default)
        {
            if (!_config.Enabled)
            {
                throw new InvalidOperationException("Screen awareness is not enabled. Call SetEnabled(true) first.");
            }

            ScreenCaptureResult capture;
            if (monitorIndex.HasValue)
            {
                capture = await _captureService.CaptureMonitorAsync(monitorIndex.Value, ct);
            }
            else
            {
                capture = await _captureService.CapturePrimaryAsync(ct);
            }

            if (!capture.Success)
            {
                throw new InvalidOperationException($"Screen capture failed: {capture.ErrorMessage}");
            }

            OcrResultCollection ocrResult = new OcrResultCollection();
            if (_config.OcrEnabled && capture.ImageBytes != null && capture.ImageBytes.Length > 0)
            {
                ocrResult = await _ocrService.RecognizeAsync(capture.ImageBytes, _config.PreferredOcrLanguage, ct);
            }

            ScreenAnalysisResult analysis = await _analysisService.AnalyzeAsync(capture, userQuestion, ct);

            _currentContext = new ScreenContext
            {
                Capture = capture,
                Ocr = ocrResult,
                Analysis = analysis,
                ActiveWindow = capture.ActiveWindow,
                Monitors = new List<MonitorInfo>(_captureService.GetMonitors()),
                UserQuestion = userQuestion,
                AnalysisSource = analysis.AnalysisProvider,
                OverallConfidence = analysis.Confidence,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(_config.ScreenshotTempLifetimeMinutes)
            };

            return _currentContext;
        }

        public async Task<ScreenContext> CaptureAndExtractTextAsync(int? monitorIndex = null, CancellationToken ct = default)
        {
            if (!_config.Enabled)
            {
                throw new InvalidOperationException("Screen awareness is not enabled. Call SetEnabled(true) first.");
            }

            ScreenCaptureResult capture;
            if (monitorIndex.HasValue)
            {
                capture = await _captureService.CaptureMonitorAsync(monitorIndex.Value, ct);
            }
            else
            {
                capture = await _captureService.CapturePrimaryAsync(ct);
            }

            if (!capture.Success)
            {
                throw new InvalidOperationException($"Screen capture failed: {capture.ErrorMessage}");
            }

            OcrResultCollection ocrResult = await _ocrService.RecognizeAsync(capture.ImageBytes, _config.PreferredOcrLanguage, ct);

            _currentContext = new ScreenContext
            {
                Capture = capture,
                Ocr = ocrResult,
                ActiveWindow = capture.ActiveWindow,
                Monitors = new List<MonitorInfo>(_captureService.GetMonitors()),
                AnalysisSource = "OCR",
                OverallConfidence = ocrResult.Success ? 0.7 : 0.0,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(_config.ScreenshotTempLifetimeMinutes)
            };

            return _currentContext;
        }

        public async Task<ScreenContext> DetectErrorsAsync(int? monitorIndex = null, CancellationToken ct = default)
        {
            if (!_config.Enabled)
            {
                throw new InvalidOperationException("Screen awareness is not enabled. Call SetEnabled(true) first.");
            }

            ScreenCaptureResult capture;
            if (monitorIndex.HasValue)
            {
                capture = await _captureService.CaptureMonitorAsync(monitorIndex.Value, ct);
            }
            else
            {
                capture = await _captureService.CapturePrimaryAsync(ct);
            }

            if (!capture.Success)
            {
                throw new InvalidOperationException($"Screen capture failed: {capture.ErrorMessage}");
            }

            ScreenAnalysisResult analysis = await _analysisService.DetectErrorAsync(capture, ct);

            _currentContext = new ScreenContext
            {
                Capture = capture,
                Analysis = analysis,
                ActiveWindow = capture.ActiveWindow,
                Monitors = new List<MonitorInfo>(_captureService.GetMonitors()),
                UserQuestion = "Error detection",
                AnalysisSource = analysis.AnalysisProvider,
                OverallConfidence = analysis.Confidence,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(_config.ScreenshotTempLifetimeMinutes)
            };

            return _currentContext;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
        }
    }
}