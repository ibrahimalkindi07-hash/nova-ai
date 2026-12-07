using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core.ScreenAwareness
{
    public sealed class ScreenAnalysisResult
    {
        public string Summary { get; set; } = string.Empty;
        public string DetailedAnalysis { get; set; } = string.Empty;
        public List<string> VisibleApplications { get; set; } = new List<string>();
        public List<string> VisibleText { get; set; } = new List<string>();
        public List<string> VisibleElements { get; set; } = new List<string>();
        public string DetectedError { get; set; } = string.Empty;
        public string SuggestedAction { get; set; } = string.Empty;
        public double Confidence { get; set; }
        public string AnalysisProvider { get; set; } = string.Empty;
        public TimeSpan AnalysisDuration { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
        public List<string> Warnings { get; set; } = new List<string>();
    }

    public interface IScreenAnalysisService : IDisposable
    {
        Task<ScreenAnalysisResult> AnalyzeAsync(ScreenCaptureResult capture, string userQuestion, CancellationToken ct = default);
        Task<ScreenAnalysisResult> AnalyzeAsync(ScreenCaptureResult capture, CancellationToken ct = default);
        Task<ScreenAnalysisResult> DetectErrorAsync(ScreenCaptureResult capture, CancellationToken ct = default);
        Task<ScreenAnalysisResult> AnalyzeCodeAsync(ScreenCaptureResult capture, CancellationToken ct = default);
        Task<ScreenAnalysisResult> AnalyzeWebpageAsync(ScreenCaptureResult capture, CancellationToken ct = default);
        Task<string> ExtractTextAsync(ScreenCaptureResult capture, CancellationToken ct = default);
    }
}