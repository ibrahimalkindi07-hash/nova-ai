using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Orchestrator;
using Nova.Utilities;

namespace Nova.Core.ScreenAwareness
{
    public sealed class ScreenAnalysisService : IScreenAnalysisService, IDisposable
    {
        private readonly IScreenCaptureService _captureService;
        private readonly IOcrService _ocrService;
        private readonly IAiRouter _aiRouter;
        private readonly IActiveWindowService _windowService;
        private bool _disposed = false;

        public ScreenAnalysisService(
            IScreenCaptureService captureService,
            IOcrService ocrService,
            IAiRouter aiRouter,
            IActiveWindowService windowService)
        {
            _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
            _ocrService = ocrService ?? throw new ArgumentNullException(nameof(ocrService));
            _aiRouter = aiRouter ?? throw new ArgumentNullException(nameof(aiRouter));
            _windowService = windowService ?? throw new ArgumentNullException(nameof(windowService));
        }

        public async Task<ScreenAnalysisResult> AnalyzeAsync(
            ScreenCaptureResult capture,
            string userQuestion,
            CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                if (!capture.Success)
                {
                    return CreateFailureResult("Screen capture failed", sw.Elapsed);
                }

                // Step 1: Perform OCR if enabled
                OcrResultCollection ocrResult = null;
                if (capture.ImageBytes != null && capture.ImageBytes.Length > 0)
                {
                    try
                    {
                        ocrResult = await _ocrService.RecognizeAsync(capture, ct);
                    }
                    catch (Exception ex)
                    {
                        ErrorHandler.Handle(ex, "ScreenAnalysisService OCR");
                    }
                }

                // Step 2: Build context for vision model
                var context = BuildAnalysisContext(capture, ocrResult);

                // Step 3: Use vision-capable AI model for analysis
                var analysis = await PerformVisionAnalysisAsync(capture, userQuestion, context, ct);

                sw.Stop();
                analysis.AnalysisDuration = sw.Elapsed;
                analysis.AnalysisProvider = "Vision Model";

                return analysis;
            }
            catch (Exception ex)
            {
                sw.Stop();
                ErrorHandler.Handle(ex, "ScreenAnalysisService.AnalyzeAsync");
                return CreateFailureResult(ex.Message, sw.Elapsed);
            }
        }

        public async Task<ScreenAnalysisResult> AnalyzeAsync(ScreenCaptureResult capture, CancellationToken ct = default)
        {
            return await AnalyzeAsync(capture, "Describe what is visible on this screen in detail.", ct);
        }

        public async Task<ScreenAnalysisResult> DetectErrorAsync(ScreenCaptureResult capture, CancellationToken ct = default)
        {
            return await AnalyzeAsync(capture, "Is there an error message, crash dialog, or error message visible on the screen? If so, extract the error message, application name, and suggest what might be wrong.", ct);
        }

        public async Task<ScreenAnalysisResult> AnalyzeCodeAsync(ScreenCaptureResult capture, CancellationToken ct = default)
        {
            return await AnalyzeAsync(capture, "Is there code visible on the screen? If so, read the code, identify the language, explain what it does, and identify any errors or issues you can see.", ct);
        }

        public async Task<ScreenAnalysisResult> AnalyzeWebpageAsync(ScreenCaptureResult capture, CancellationToken ct = default)
        {
            return await AnalyzeAsync(capture, "Is there a webpage visible? If so, summarize the page content, identify the site, and describe what the user might be looking at.", ct);
        }

        public async Task<string> ExtractTextAsync(ScreenCaptureResult capture, CancellationToken ct = default)
        {
            try
            {
                var ocrResult = await _ocrService.RecognizeAsync(capture, ct);
                return ocrResult.FullText;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "ScreenAnalysisService.ExtractTextAsync");
                return string.Empty;
            }
        }

        private string BuildAnalysisContext(ScreenCaptureResult capture, OcrResultCollection ocrResult)
        {
            var context = new List<string>();

            context.Add($"Screen: {capture.Width}x{capture.Height} on {capture.Monitor.DeviceName} (Primary: {capture.Monitor.IsPrimary})");

            if (!string.IsNullOrWhiteSpace(capture.ActiveWindow.Title))
            {
                context.Add($"Active Window: {capture.ActiveWindow.Title} ({capture.ActiveWindow.ProcessName})");
            }

            if (ocrResult?.Success == true && !string.IsNullOrWhiteSpace(ocrResult.FullText))
            {
                context.Add($"OCR Text ({ocrResult.Regions.Count} regions): {ocrResult.FullText.Substring(0, Math.Min(2000, ocrResult.FullText.Length))}");
            }

            var monitors = _captureService.GetMonitors();
            context.Add($"Monitors: {string.Join(", ", monitors.Select(m => $"{m.DeviceName} ({m.Width}x{m.Height})"))}");

            return string.Join("\n", context);
        }

        private async Task<ScreenAnalysisResult> PerformVisionAnalysisAsync(
            ScreenCaptureResult capture,
            string userQuestion,
            string context,
            CancellationToken ct)
        {
            var prompt = BuildVisionPrompt(userQuestion, context, capture);

            var analysis = new IntentAnalysis(
                IntentCategory.Reasoning,
                ModelCapability.Vision | ModelCapability.Reasoning | ModelCapability.GeneralKnowledge,
                confidence: 0.9,
                notes: "screen analysis");

            try
            {
                var routerResult = await _aiRouter.RouteAsync(analysis, prompt, Array.Empty<ConversationTurn>(), ct);

                if (string.IsNullOrWhiteSpace(routerResult.Reply))
                {
                    return CreateFailureResult("Vision model returned empty response", TimeSpan.Zero);
                }

                return ParseAnalysisResponse(routerResult.Reply);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "ScreenAnalysisService.PerformVisionAnalysisAsync");

                // Fallback: use OCR text only
                return CreateFallbackResult(ex.Message);
            }
        }

        private string BuildVisionPrompt(string userQuestion, string context, ScreenCaptureResult capture)
        {
            return $@"You are analyzing a screenshot of the user's screen.

CONTEXT:
{context}

USER QUESTION: {userQuestion}

Please provide a detailed analysis answering the user's question. Be specific about what you see.
If there's an error message, extract it exactly.
If there's code, identify the language and explain it.
If there's an error, explain what it likely means and suggest next steps.

Respond in a clear, structured way.";
        }

        private ScreenAnalysisResult ParseAnalysisResponse(string response)
        {
            var result = new ScreenAnalysisResult
            {
                Summary = response,
                DetailedAnalysis = response,
                Success = true,
                Confidence = 0.85,
                AnalysisProvider = "Vision Model"
            };

            if (response.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                response.Contains("Error", StringComparison.OrdinalIgnoreCase))
            {
                result.DetectedError = "Error detected in analysis";
            }

            return result;
        }

        private ScreenAnalysisResult CreateFailureResult(string errorMessage, TimeSpan duration)
        {
            return new ScreenAnalysisResult
            {
                Success = false,
                ErrorMessage = errorMessage,
                AnalysisDuration = duration,
                Summary = $"Analysis failed: {errorMessage}"
            };
        }

        private ScreenAnalysisResult CreateFallbackResult(string errorMessage)
        {
            return new ScreenAnalysisResult
            {
                Success = true,
                Summary = "Screen analysis completed with limited capability (vision model unavailable).",
                DetailedAnalysis = $"Could not perform full vision analysis: {errorMessage}. Only basic OCR and context available.",
                Confidence = 0.4,
                AnalysisProvider = "Fallback (OCR + Context)",
                Warnings = new List<string> { "Vision model unavailable - limited analysis" }
            };
        }

        public void Dispose() { }
    }
}