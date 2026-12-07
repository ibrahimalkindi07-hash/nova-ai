using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Core.ScreenAwareness;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Analyzes screen content using OCR and vision models.
    /// </summary>
    public sealed class ScreenAnalysisTool : AgentToolBase
    {
        private readonly IScreenAnalysisService _analysisService;
        private readonly IScreenCaptureService _captureService;

        public ScreenAnalysisTool(IScreenAnalysisService analysisService, IScreenCaptureService captureService)
            : base(
                "screen_analyze",
                "Analyze what's on the screen. Parameters: question (string, required), monitor (int, optional), window (bool, optional - capture active window). Uses OCR + vision model to answer questions about screen content.",
                ToolCategory.Research,
                timeoutMs: 60_000)
        {
            _analysisService = analysisService ?? throw new ArgumentNullException(nameof(analysisService));
            _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var question = p.GetString("question");
            if (string.IsNullOrWhiteSpace(question))
                return ToolResult.Failure("Missing required parameter 'question'.");

            var monitorIndex = p.GetInt("monitor", -1);
            var captureWindow = p.GetBool("window", false);

            try
            {
                ScreenCaptureResult capture;

                if (p.GetBool("window", false))
                {
                    var captureResult = await _captureService.CaptureActiveWindowAsync(ct);
                    if (!captureResult.Success)
                        return ToolResult.Failure($"Screen capture failed: {captureResult.ErrorMessage}");
                    capture = captureResult;
                }
                else if (monitorIndex >= 0)
                {
                    var captureResult = await _captureService.CaptureMonitorAsync(monitorIndex, ct);
                    if (!captureResult.Success)
                        return ToolResult.Failure($"Screen capture failed: {captureResult.ErrorMessage}");
                    capture = captureResult;
                }
                else
                {
                    var captureResult = await _captureService.CapturePrimaryAsync(ct);
                    if (!captureResult.Success)
                        return ToolResult.Failure($"Screen capture failed: {captureResult.ErrorMessage}");
                    capture = captureResult;
                }

                var result = await _analysisService.AnalyzeAsync(capture, question, ct);

                if (!result.Success)
                {
                    return ToolResult.Failure($"Screen analysis failed: {result.ErrorMessage}");
                }

                var details = new List<string>
                {
                    $"Confidence: {result.Confidence:P0}",
                    $"Provider: {result.AnalysisProvider}",
                    $"Duration: {result.AnalysisDuration.TotalSeconds:F1}s"
                };

                if (!string.IsNullOrWhiteSpace(result.DetectedError))
                    details.Add($"Error detected: {result.DetectedError}");

                if (!string.IsNullOrWhiteSpace(result.SuggestedAction))
                    details.Add($"Suggested: {result.SuggestedAction}");

                if (result.VisibleApplications.Count > 0)
                    details.Add($"Apps: {string.Join(", ", result.VisibleApplications)}");

                if (result.VisibleText.Count > 0)
                    details.Add($"Text found: {string.Join("; ", result.VisibleText.Take(5))}");

                return ToolResult.Ok(
                    result.Summary,
                    string.Join("\n", details));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "screen_analyze tool");
                return ToolResult.Failure($"Screen analysis failed: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Tool for detecting errors on screen.
    /// </summary>
    public sealed class ScreenErrorDetectTool : AgentToolBase
    {
        private readonly IScreenAnalysisService _analysisService;
        private readonly IScreenCaptureService _captureService;

        public ScreenErrorDetectTool(IScreenAnalysisService analysisService, IScreenCaptureService captureService)
            : base(
                "screen_error_detect",
                "Detect errors on the screen. Parameters: monitor (int, optional). Captures screen and looks for error messages, crash dialogs, or error indicators.",
                ToolCategory.Research,
                timeoutMs: 30_000)
        {
            _analysisService = analysisService ?? throw new ArgumentNullException(nameof(analysisService));
            _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var monitorIndex = p.GetInt("monitor", -1);

            try
            {
                ScreenCaptureResult capture;

                if (monitorIndex >= 0)
                {
                    var captureResult = await _captureService.CaptureMonitorAsync(monitorIndex, ct);
                    if (!captureResult.Success)
                        return ToolResult.Failure($"Screen capture failed: {captureResult.ErrorMessage}");
                    capture = captureResult;
                }
                else
                {
                    var captureResult = await _captureService.CapturePrimaryAsync(ct);
                    if (!captureResult.Success)
                        return ToolResult.Failure($"Screen capture failed: {captureResult.ErrorMessage}");
                    capture = captureResult;
                }

                var detectionResult = await _analysisService.DetectErrorAsync(capture, ct);

                if (!detectionResult.Success)
                {
                    return ToolResult.Failure($"Error detection failed: {detectionResult.ErrorMessage}");
                }

                var details = new List<string>
                {
                    $"Confidence: {detectionResult.Confidence:P0}",
                    $"Provider: {detectionResult.AnalysisProvider}"
                };

                if (!string.IsNullOrWhiteSpace(detectionResult.DetectedError))
                    details.Add($"Error: {detectionResult.DetectedError}");

                if (!string.IsNullOrWhiteSpace(detectionResult.SuggestedAction))
                    details.Add($"Suggested: {detectionResult.SuggestedAction}");

                return ToolResult.Ok(detectionResult.Summary, string.Join("\n", details));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "screen_error_detect tool");
                return ToolResult.Failure($"Error detection failed: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Tool for reading text from the screen using OCR.
    /// </summary>
    public sealed class ScreenOcrTool : AgentToolBase
    {
        private readonly IOcrService _ocrService;
        private readonly IScreenCaptureService _captureService;

        public ScreenOcrTool(IOcrService ocrService, IScreenCaptureService captureService)
            : base(
                "screen_ocr",
                "Extract text from the screen using OCR. Parameters: monitor (int, optional), region (string 'x,y,w,h' optional).",
                ToolCategory.SystemInfo,
                timeoutMs: 20_000)
        {
            _ocrService = ocrService ?? throw new ArgumentNullException(nameof(ocrService));
            _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var monitorIndex = p.GetInt("monitor", -1);
            var regionStr = p.GetString("region");

            try
            {
                ScreenCaptureResult capture;

                if (!string.IsNullOrWhiteSpace(regionStr))
                {
                    var parts = regionStr.Split(',', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 4 || !parts.All(part => int.TryParse(part.Trim(), out _)))
                        return ToolResult.Failure("Invalid region format. Use 'x,y,width,height'.");
                    var x = int.Parse(parts[0].Trim());
                    var y = int.Parse(parts[1].Trim());
                    var w = int.Parse(parts[2].Trim());
                    var h = int.Parse(parts[3].Trim());
                    var monitor = _captureService.GetMonitor(p.GetInt("monitor", 0)) ?? _captureService.GetPrimaryMonitor();
                    var region = new Rectangle(x, y, w, h);
                    var captureResult = await _captureService.CaptureRegionAsync(monitor, region, ct);
                    if (!captureResult.Success)
                        return ToolResult.Failure($"Screen capture failed: {captureResult.ErrorMessage}");
                    capture = captureResult;
                }
                else if (monitorIndex >= 0)
                {
                    var captureResult = await _captureService.CaptureMonitorAsync(monitorIndex, ct);
                    if (!captureResult.Success)
                        return ToolResult.Failure($"Screen capture failed: {captureResult.ErrorMessage}");
                    capture = captureResult;
                }
                else
                {
                    var captureResult = await _captureService.CapturePrimaryAsync(ct);
                    if (!captureResult.Success)
                        return ToolResult.Failure($"Screen capture failed: {captureResult.ErrorMessage}");
                    capture = captureResult;
                }

                var ocrResult = await _ocrService.RecognizeAsync(capture, CancellationToken.None);

                if (!ocrResult.Success)
                {
                    return ToolResult.Failure($"OCR failed: {ocrResult.ErrorMessage}");
                }

                if (string.IsNullOrWhiteSpace(ocrResult.FullText))
                {
                    return ToolResult.Ok("No text detected on screen.");
                }

                var details = $"Regions: {ocrResult.Regions.Count}\nLanguage: {ocrResult.DetectedLanguage}\n\nText:\n{ocrResult.FullText}";

                return ToolResult.Ok($"Found {ocrResult.Regions.Count} text region(s)", details);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "screen_ocr tool");
                return ToolResult.Failure($"OCR failed: {ex.Message}");
            }
        }
    }
}