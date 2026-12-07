using System;
using System.Collections.Generic;

namespace Nova.Core.ScreenAwareness
{
    public sealed class ScreenContext
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresAtUtc { get; set; } = DateTime.UtcNow.AddMinutes(5);

        public ScreenCaptureResult Capture { get; set; } = new ScreenCaptureResult();
        public OcrResultCollection Ocr { get; set; } = new OcrResultCollection();
        public ScreenAnalysisResult Analysis { get; set; } = new ScreenAnalysisResult();
        public ActiveWindowInfo ActiveWindow { get; set; } = new ActiveWindowInfo();
        public List<MonitorInfo> Monitors { get; set; } = new List<MonitorInfo>();

        public string UserQuestion { get; set; } = string.Empty;
        public string AnalysisSource { get; set; } = string.Empty;
        public double OverallConfidence { get; set; }
        public bool IsExpired => DateTime.UtcNow > ExpiresAtUtc;
    }

    public sealed class ScreenAwarenessConfig
    {
        public bool Enabled { get; set; } = false;
        public int DefaultCaptureQuality { get; set; } = 85;
        public int MaxCaptureWidth { get; set; } = 1920;
        public int MaxCaptureHeight { get; set; } = 1080;
        public int DefaultMonitorIndex { get; set; } = 0;
        public bool OcrEnabled { get; set; } = true;
        public string PreferredOcrLanguage { get; set; } = "eng";
        public string PreferredVisionProvider { get; set; } = string.Empty;
        public int CaptureTimeoutSeconds { get; set; } = 10;
        public int VisionTimeoutSeconds { get; set; } = 30;
        public int ScreenshotTempLifetimeMinutes { get; set; } = 5;
        public bool AutoDisposeScreenshots { get; set; } = true;
    }

    public interface IScreenAwarenessManager : IDisposable
    {
        ScreenAwarenessConfig Config { get; }
        bool IsEnabled { get; }
        void SetEnabled(bool enabled);
        void UpdateConfig(Action<ScreenAwarenessConfig> update);
        ScreenContext? CurrentContext { get; }
        ScreenContext? GetContext(Guid id);
        void ClearContext();
        Task<ScreenContext> CaptureAndAnalyzeAsync(string userQuestion, int? monitorIndex = null, CancellationToken ct = default);
        Task<ScreenContext> CaptureAndExtractTextAsync(int? monitorIndex = null, CancellationToken ct = default);
        Task<ScreenContext> DetectErrorsAsync(int? monitorIndex = null, CancellationToken ct = default);
    }
}