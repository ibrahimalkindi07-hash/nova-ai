using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Core.ScreenAwareness;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    public sealed class WebResearchTool : AgentToolBase
    {
        private readonly IWebResearchPipeline _pipeline;

        public WebResearchTool(IWebResearchPipeline pipeline)
            : base("web_research", "Perform deep web research on a topic. Searches, fetches, extracts, and synthesizes an answer with citations. Parameters: query (string), max_sources (int, default 5).", ToolCategory.Research, timeoutMs: 60_000)
        {
            _pipeline = pipeline;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var query = p.GetString("query");
            if (string.IsNullOrWhiteSpace(query))
                return ToolResult.Failure("Missing 'query' parameter.");

            var maxSources = Math.Clamp(p.GetInt("max_sources", 5), 1, 10);

            try
            {
                var result = await _pipeline.ResearchAsync(query, maxSources, ct);

                if (!result.IsComplete)
                {
                    return ToolResult.Failure($"Research incomplete: {result.ErrorMessage}");
                }

                var summary = result.SynthesizedAnswer;
                var details = $"Sources: {result.Sources.Count}\nCitations:\n{string.Join("\n", result.Citations)}";

                return ToolResult.Ok(summary, details);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "web_research tool");
                return ToolResult.Failure($"Research failed: {ex.Message}");
            }
        }
    }

    public sealed class GuiAutomationTool : AgentToolBase
    {
        private readonly IGuiAutomation _gui;

        public GuiAutomationTool(IGuiAutomation gui)
            : base("gui_automate", "Automate GUI interactions using Windows UI Automation or PyAutoGUI fallback. Parameters: action (string: click, type, key, scroll, drag, screenshot, wait), target (string, element name), x/y (int, coordinates), text (string, for typing), keys (string, for key combos).", ToolCategory.SystemInfo, requiresConfirmation: true, timeoutMs: 30_000)
        {
            _gui = gui;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action' parameter.");

            try
            {
                return action switch
                {
                    "click" => await ExecuteClickAsync(p, ct),
                    "double_click" => await ExecuteDoubleClickAsync(p, ct),
                    "right_click" => await ExecuteRightClickAsync(p, ct),
                    "click_at" => await ExecuteClickAtAsync(p, ct),
                    "type" => await ExecuteTypeAsync(p, ct),
                    "key" => await ExecuteKeyAsync(p, ct),
                    "send_keys" => await ExecuteSendKeysAsync(p, ct),
                    "drag" => await ExecuteDragAsync(p, ct),
                    "scroll" => await ExecuteScrollAsync(p, ct),
                    "screenshot" => await ExecuteScreenshotAsync(p, ct),
                    "wait" => await ExecuteWaitAsync(p, ct),
                    "find" => await ExecuteFindAsync(p, ct),
                    "focus" => await ExecuteFocusAsync(p, ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'. Use: click, double_click, right_click, click_at, type, key, send_keys, drag, scroll, screenshot, wait, find, focus")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "gui_automate tool");
                return ToolResult.Failure($"GUI automation failed: {ex.Message}");
            }
        }

        private async Task<ToolResult> ExecuteClickAsync(ToolParameters p, CancellationToken ct)
        {
            var target = p.GetString("target");
            if (string.IsNullOrWhiteSpace(target))
                return ToolResult.Failure("Missing 'target' for click action.");

            var ok = await _gui.ClickAsync(target, ct);
            return ok ? ToolResult.Ok($"Clicked '{target}'.") : ToolResult.Failure($"Could not click '{target}'.");
        }

        private async Task<ToolResult> ExecuteDoubleClickAsync(ToolParameters p, CancellationToken ct)
        {
            var target = p.GetString("target");
            if (string.IsNullOrWhiteSpace(target))
                return ToolResult.Failure("Missing 'target' for double_click action.");

            var ok = await _gui.DoubleClickAsync(target, ct);
            return ok ? ToolResult.Ok($"Double-clicked '{target}'.") : ToolResult.Failure($"Could not double-click '{target}'.");
        }

        private async Task<ToolResult> ExecuteRightClickAsync(ToolParameters p, CancellationToken ct)
        {
            var target = p.GetString("target");
            if (string.IsNullOrWhiteSpace(target))
                return ToolResult.Failure("Missing 'target' for right_click action.");

            var ok = await _gui.RightClickAsync(target, ct);
            return ok ? ToolResult.Ok($"Right-clicked '{target}'.") : ToolResult.Failure($"Could not right-click '{target}'.");
        }

        private async Task<ToolResult> ExecuteClickAtAsync(ToolParameters p, CancellationToken ct)
        {
            var x = p.GetInt("x");
            var y = p.GetInt("y");
            if (x == 0 && y == 0)
                return ToolResult.Failure("Missing 'x' and 'y' coordinates for click_at.");

            var ok = await _gui.ClickAtAsync(x, y, ct);
            return ok ? ToolResult.Ok($"Clicked at ({x}, {y}).") : ToolResult.Failure($"Could not click at ({x}, {y}).");
        }

        private async Task<ToolResult> ExecuteTypeAsync(ToolParameters p, CancellationToken ct)
        {
            var text = p.GetString("text");
            if (string.IsNullOrWhiteSpace(text))
                return ToolResult.Failure("Missing 'text' for type action.");

            var ok = await _gui.TypeTextAsync(text, ct);
            return ok ? ToolResult.Ok($"Typed text.") : ToolResult.Failure("Failed to type text.");
        }

        private async Task<ToolResult> ExecuteKeyAsync(ToolParameters p, CancellationToken ct)
        {
            var key = p.GetString("key") ?? p.GetString("keys");
            if (string.IsNullOrWhiteSpace(key))
                return ToolResult.Failure("Missing 'key' for key action.");

            var ok = await _gui.PressKeyAsync(key, ct);
            return ok ? ToolResult.Ok($"Pressed key: {key}") : ToolResult.Failure($"Failed to press key: {key}");
        }

        private async Task<ToolResult> ExecuteSendKeysAsync(ToolParameters p, CancellationToken ct)
        {
            var keys = p.GetString("keys");
            if (string.IsNullOrWhiteSpace(keys))
                return ToolResult.Failure("Missing 'keys' for send_keys action.");

            var ok = await _gui.SendKeysAsync(keys, ct);
            return ok ? ToolResult.Ok($"Sent keys: {keys}") : ToolResult.Failure($"Failed to send keys: {keys}");
        }

        private async Task<ToolResult> ExecuteDragAsync(ToolParameters p, CancellationToken ct)
        {
            var fromX = p.GetInt("from_x");
            var fromY = p.GetInt("from_y");
            var toX = p.GetInt("to_x");
            var toY = p.GetInt("to_y");

            if (fromX == 0 && fromY == 0 && toX == 0 && toY == 0)
                return ToolResult.Failure("Missing drag coordinates (from_x, from_y, to_x, to_y).");

            var ok = await _gui.DragAsync(fromX, fromY, toX, toY, ct);
            return ok ? ToolResult.Ok($"Dragged from ({fromX}, {fromY}) to ({toX}, {toY}).") : ToolResult.Failure("Drag failed.");
        }

        private async Task<ToolResult> ExecuteScrollAsync(ToolParameters p, CancellationToken ct)
        {
            var x = p.GetInt("x");
            var y = p.GetInt("y");
            var delta = p.GetInt("delta", 120);

            var ok = await _gui.ScrollAsync(x, y, delta, ct);
            return ok ? ToolResult.Ok($"Scrolled at ({x}, {y}) by {delta}.") : ToolResult.Failure("Scroll failed.");
        }

        private async Task<ToolResult> ExecuteScreenshotAsync(ToolParameters p, CancellationToken ct)
        {
            var x = p.GetInt("x");
            var y = p.GetInt("y");
            var w = p.GetInt("width");
            var h = p.GetInt("height");

            ScreenRegion? region = null;
            if (w > 0 && h > 0)
            {
                region = new ScreenRegion { X = x, Y = y, Width = w, Height = h };
            }

            var png = await _gui.CaptureScreenAsync(region, ct);
            if (png.Length == 0)
                return ToolResult.Failure("Screenshot failed.");

            var base64 = Convert.ToBase64String(png);
            return ToolResult.Ok($"Screenshot captured ({png.Length} bytes).", $"base64_png={base64}");
        }

        private async Task<ToolResult> ExecuteWaitAsync(ToolParameters p, CancellationToken ct)
        {
            var target = p.GetString("target");
            var timeoutMs = p.GetInt("timeout", 10000);

            if (string.IsNullOrWhiteSpace(target))
                return ToolResult.Failure("Missing 'target' for wait action.");

            var ok = await _gui.WaitForElementAsync(target, TimeSpan.FromMilliseconds(timeoutMs), ct);
            return ok ? ToolResult.Ok($"Element '{target}' appeared.") : ToolResult.Failure($"Element '{target}' did not appear within {timeoutMs}ms.");
        }

        private async Task<ToolResult> ExecuteFindAsync(ToolParameters p, CancellationToken ct)
        {
            var target = p.GetString("target");
            if (string.IsNullOrWhiteSpace(target))
                return ToolResult.Failure("Missing 'target' for find action.");

            var elements = await _gui.FindElementsAsync(target, ct);
            if (elements.Count == 0)
                return ToolResult.Ok($"No elements found matching '{target}'.");

            var lines = elements.Select(e => $"- {e.Name} [{e.ClassName}] at ({e.Bounds.X},{e.Bounds.Y}) {e.Bounds.Width}x{e.Bounds.Height}").ToList();
            return ToolResult.Ok($"Found {elements.Count} element(s) matching '{target}'.", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteFocusAsync(ToolParameters p, CancellationToken ct)
        {
            var element = await _gui.GetFocusedElementAsync(ct);
            if (element == null)
                return ToolResult.Ok("No focused element.");

            return ToolResult.Ok($"Focused: {element.Name} [{element.ClassName}] at ({element.Bounds.X},{element.Bounds.Y})");
        }
    }

    public sealed class OfflineCoreTool : AgentToolBase
    {
        private readonly IOfflineCore _offlineCore;

        public OfflineCoreTool(IOfflineCore offlineCore)
            : base("offline_core", "Use Nova's offline capabilities when no internet/AI is available. Parameters: query (string) - what you want to do offline.", ToolCategory.General, timeoutMs: 30_000)
        {
            _offlineCore = offlineCore;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var query = p.GetString("query");
            if (string.IsNullOrWhiteSpace(query))
                return ToolResult.Failure("Missing 'query' parameter.");

            try
            {
                var result = await _offlineCore.HandleOfflineRequestAsync(query, ct);
                return ToolResult.Ok(result);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "offline_core tool");
                return ToolResult.Failure($"Offline core error: {ex.Message}");
            }
        }
    }

    public sealed class MultiModelVerifyTool : AgentToolBase
    {
        private readonly MultiModelVerifier _verifier;

        public MultiModelVerifyTool(MultiModelVerifier verifier)
            : base("verify_result", "Verify an important result using a second AI model. Parameters: task_description (string), primary_result (string), capability (string - coding/reasoning/math/writing/vision/research). Requires confirmation.", ToolCategory.General, requiresConfirmation: true, timeoutMs: 60_000)
        {
            _verifier = verifier;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var taskDescription = p.GetString("task_description");
            var primaryResult = p.GetString("primary_result");
            var capabilityStr = p.GetString("capability", "reasoning");

            if (string.IsNullOrWhiteSpace(taskDescription) || string.IsNullOrWhiteSpace(primaryResult))
                return ToolResult.Failure("Missing 'task_description' or 'primary_result'.");

            var capability = ParseCapability(capabilityStr);

            var result = await _verifier.VerifyAsync(taskDescription, primaryResult, capability, ct);

            var summary = result.IsVerified
                ? $"VERIFIED by {result.VerifierModelId}: {result.Agreement}"
                : $"VERIFICATION FAILED by {result.VerifierModelId}: {result.Agreement}";

            return ToolResult.Ok(summary, $"Primary: {result.PrimaryResult}\nVerifier: {result.VerifierResult}\nAgreement: {result.Agreement}\nLevel: {result.AgreementLevel}");
        }

        private static ModelCapability ParseCapability(string cap)
        {
            return cap.ToLowerInvariant() switch
            {
                "coding" => ModelCapability.Coding,
                "debugging" => ModelCapability.Debugging,
                "reasoning" => ModelCapability.Reasoning,
                "math" => ModelCapability.Math,
                "writing" => ModelCapability.Writing,
                "vision" => ModelCapability.Vision,
                "research" => ModelCapability.Research,
                "summarization" => ModelCapability.Summarization,
                "planning" => ModelCapability.Planning,
                _ => ModelCapability.Reasoning
            };
        }
    }

    public sealed class VpnTool : AgentToolBase
    {
        private readonly IVpnManager _vpnManager;

        public VpnTool(IVpnManager vpnManager)
            : base("vpn_control", "Control VPN connections. Parameters: action (string: status, connect, disconnect, reconnect), provider (string, optional), profile (string, optional).", ToolCategory.SystemInfo, requiresConfirmation: true, timeoutMs: 30_000)
        {
            _vpnManager = vpnManager;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action' parameter.");

            try
            {
                return action switch
                {
                    "status" => await ExecuteStatusAsync(ct),
                    "connect" => await ExecuteConnectAsync(p, ct),
                    "disconnect" => await ExecuteDisconnectAsync(ct),
                    "reconnect" => await ExecuteReconnectAsync(ct),
                    "profiles" => await ExecuteProfilesAsync(p, ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'. Use: status, connect, disconnect, reconnect, profiles")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "vpn_control tool");
                return ToolResult.Failure($"VPN control failed: {ex.Message}");
            }
        }

        private async Task<ToolResult> ExecuteStatusAsync(CancellationToken ct)
        {
            var status = await _vpnManager.GetOverallStatusAsync(ct);
            var lines = new List<string>
            {
                $"State: {status.State}",
                $"Profile: {status.ProfileName}",
                $"Server: {status.ServerName}",
                $"Public IP: {status.PublicIp}",
                $"Connected: {status.ConnectedAt?.ToString() ?? "N/A"}"
            };
            if (!string.IsNullOrWhiteSpace(status.ErrorMessage))
                lines.Add($"Error: {status.ErrorMessage}");

            return ToolResult.Ok($"VPN Status: {status.State}", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteConnectAsync(ToolParameters p, CancellationToken ct)
        {
            var provider = p.GetString("provider", "Windows");
            var profile = p.GetString("profile");

            if (string.IsNullOrWhiteSpace(profile))
            {
                var prov = _vpnManager.GetProvider(provider);
                var profiles = prov?.GetProfiles() ?? Array.Empty<VpnProfile>();
                if (profiles.Count == 0)
                    return ToolResult.Failure($"No VPN profiles found for provider '{provider}'.");

                var profileList = string.Join(", ", profiles.Select(p => p.Name));
                return ToolResult.Failure($"Please specify a profile. Available: {profileList}");
            }

            var status = await _vpnManager.ConnectAsync(provider, profile, ct);
            return status.State == VpnConnectionState.Connected
                ? ToolResult.Ok($"VPN connected: {status.ProfileName} ({status.ServerName})")
                : ToolResult.Failure($"VPN connection failed: {status.ErrorMessage}");
        }

        private async Task<ToolResult> ExecuteDisconnectAsync(CancellationToken ct)
        {
            var status = await _vpnManager.DisconnectAsync(ct);
            return ToolResult.Ok($"VPN disconnected. State: {status.State}");
        }

        private async Task<ToolResult> ExecuteReconnectAsync(CancellationToken ct)
        {
            var status = await _vpnManager.GetOverallStatusAsync(ct);
            if (status.State != VpnConnectionState.Connected || string.IsNullOrWhiteSpace(status.ProfileName))
                return ToolResult.Failure("No active VPN to reconnect.");

            var provider = _vpnManager.GetProvider("Windows");
            if (provider == null) return ToolResult.Failure("Windows VPN provider not available.");

            var newStatus = await provider.ReconnectAsync(ct);
            return newStatus.State == VpnConnectionState.Connected
                ? ToolResult.Ok($"VPN reconnected: {newStatus.ProfileName}")
                : ToolResult.Failure($"VPN reconnect failed: {newStatus.ErrorMessage}");
        }

        private async Task<ToolResult> ExecuteProfilesAsync(ToolParameters p, CancellationToken ct)
        {
            var providerType = p.GetString("provider", "Windows");
            var provider = _vpnManager.GetProvider(providerType);

            if (provider == null)
                return ToolResult.Failure($"Provider '{providerType}' not found.");

            var profiles = provider.GetProfiles();
            if (profiles.Count == 0)
                return ToolResult.Ok($"No VPN profiles configured for {providerType}.");

            var lines = profiles.Select(p => $"- {p.Name} (Server: {p.Configuration.GetValueOrDefault("ServerAddress")})").ToList();
            return ToolResult.Ok($"VPN Profiles ({providerType}):", string.Join("\n", lines));
        }
    }

    /// <summary>
    /// Browser automation tool for background website interaction.
    /// Uses Windows UI Automation to control Chrome/Edge/Firefox in the background.
    /// </summary>
    public sealed class BrowserAutomationTool : AgentToolBase
    {
        private readonly IGuiAutomation _gui;
        private readonly IBrowserLauncher _browserLauncher;

        public BrowserAutomationTool(IGuiAutomation gui, IBrowserLauncher browserLauncher)
            : base("browser_automate", "Automate browser interactions in the background. Parameters: action (string: launch, navigate, click, type, scroll, extract_text, extract_links, wait_for, screenshot, close), url (string), selector (string, CSS/XPath), text (string), x/y (int), wait_ms (int). Requires confirmation for navigation/actions that modify state.", ToolCategory.Browser, requiresConfirmation: true, timeoutMs: 60_000)
        {
            _gui = gui ?? throw new ArgumentNullException(nameof(gui));
            _browserLauncher = browserLauncher ?? throw new ArgumentNullException(nameof(browserLauncher));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action' parameter. Use: launch, navigate, click, type, scroll, extract_text, extract_links, wait_for, screenshot, close");

            try
            {
                return action switch
                {
                    "launch" => await ExecuteLaunchAsync(p, ct),
                    "navigate" => await ExecuteNavigateAsync(p, ct),
                    "click" => await ExecuteClickAsync(p, ct),
                    "type" => await ExecuteTypeAsync(p, ct),
                    "scroll" => await ExecuteScrollAsync(p, ct),
                    "extract_text" => await ExecuteExtractTextAsync(p, ct),
                    "extract_links" => await ExecuteExtractLinksAsync(p, ct),
                    "wait_for" => await ExecuteWaitForAsync(p, ct),
                    "screenshot" => await ExecuteScreenshotAsync(p, ct),
                    "close" => await ExecuteCloseAsync(p, ct),
                    "focus" => await ExecuteFocusAsync(p, ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'.")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "browser_automate tool");
                return ToolResult.Failure($"Browser automation failed: {ex.Message}");
            }
        }

        private async Task<ToolResult> ExecuteLaunchAsync(ToolParameters p, CancellationToken ct)
        {
            var url = p.GetString("url");
            var browser = p.GetString("browser", "chrome");
            var headless = p.GetBool("headless", false);

            if (string.IsNullOrWhiteSpace(url))
                return ToolResult.Failure("Missing 'url' parameter for launch.");

            // Launch browser with the URL
            var opened = _browserLauncher.OpenUrl(url, browser);
            if (!opened)
                return ToolResult.Failure($"Failed to launch {browser} to {url}.");

            // Wait for browser window to appear
            await Task.Delay(1000, ct);
            var element = await _gui.WaitForElementAsync(browser, TimeSpan.FromSeconds(10), ct);
            if (!element)
                return ToolResult.Failure($"Browser window for {browser} did not appear.");

            return ToolResult.Ok($"Launched {browser} to {url}.", $"Browser window detected.");
        }

        private async Task<ToolResult> ExecuteNavigateAsync(ToolParameters p, CancellationToken ct)
        {
            var url = p.GetString("url");
            if (string.IsNullOrWhiteSpace(url))
                return ToolResult.Failure("Missing 'url' parameter for navigate.");

            // Find browser address bar and navigate
            var addressBarSelectors = new[] { "address bar", "omnibox", "url bar", "location bar" };
            GuiElement? addressBar = null;

            foreach (var selector in addressBarSelectors)
            {
                addressBar = await _gui.FindElementAsync(selector, null, null, ct);
                if (addressBar != null) break;
            }

            if (addressBar == null)
            {
                // Try clicking at top of window (common address bar location)
                var elements = await _gui.GetAllElementsAsync(ct);
                var browserWindow = elements.FirstOrDefault(e => e.Name.Contains("Chrome") || e.Name.Contains("Edge") || e.Name.Contains("Firefox"));
                if (browserWindow != null)
                {
                    await _gui.ClickAtAsync(browserWindow.Bounds.X + 100, browserWindow.Bounds.Y + 50, ct);
                    await _gui.TypeTextAsync(url, ct);
                    await _gui.PressKeyAsync("RETURN", ct);
                }
            }
            else
            {
                await _gui.ClickAsync(addressBar.Name, ct);
                await _gui.TypeTextAsync(url, ct);
                await _gui.PressKeyAsync("RETURN", ct);
            }

            await Task.Delay(p.GetInt("wait_ms", 2000), ct);
            return ToolResult.Ok($"Navigated to {url}.");
        }

        private async Task<ToolResult> ExecuteClickAsync(ToolParameters p, CancellationToken ct)
        {
            var selector = p.GetString("selector");
            if (string.IsNullOrWhiteSpace(selector))
                return ToolResult.Failure("Missing 'selector' parameter for click.");

            var element = await _gui.FindElementAsync(selector, null, null, ct);
            if (element == null)
                return ToolResult.Failure($"Element not found: {selector}");

            var ok = await _gui.ClickAsync(element.Name, ct);
            return ok ? ToolResult.Ok($"Clicked element: {selector}") : ToolResult.Failure($"Failed to click: {selector}");
        }

        private async Task<ToolResult> ExecuteTypeAsync(ToolParameters p, CancellationToken ct)
        {
            var selector = p.GetString("selector");
            var text = p.GetString("text");
            if (string.IsNullOrWhiteSpace(selector) || string.IsNullOrWhiteSpace(text))
                return ToolResult.Failure("Missing 'selector' or 'text' parameter for type.");

            var element = await _gui.FindElementAsync(selector, null, null, ct);
            if (element == null)
                return ToolResult.Failure($"Element not found: {selector}");

            await _gui.ClickAsync(element.Name, ct);
            var ok = await _gui.TypeTextAsync(text, ct);
            return ok ? ToolResult.Ok($"Typed text into: {selector}") : ToolResult.Failure($"Failed to type into: {selector}");
        }

        private async Task<ToolResult> ExecuteScrollAsync(ToolParameters p, CancellationToken ct)
        {
            var direction = p.GetString("direction", "down");
            var amount = p.GetInt("amount", 3);
            var x = p.GetInt("x");
            var y = p.GetInt("y");

            // If no coordinates, use center of browser window
            if (x == 0 && y == 0)
            {
                var elements = await _gui.GetAllElementsAsync(ct);
                var browserWindow = elements.FirstOrDefault(e => e.Name.Contains("Chrome") || e.Name.Contains("Edge") || e.Name.Contains("Firefox"));
                if (browserWindow != null)
                {
                    x = browserWindow.Bounds.X + browserWindow.Bounds.Width / 2;
                    y = browserWindow.Bounds.Y + browserWindow.Bounds.Height / 2;
                }
            }

            var delta = direction.ToLowerInvariant() == "up" ? -120 * amount : 120 * amount;
            var ok = await _gui.ScrollAsync(x, y, delta, ct);
            return ok ? ToolResult.Ok($"Scrolled {direction} by {amount}") : ToolResult.Failure("Scroll failed");
        }

        private async Task<ToolResult> ExecuteExtractTextAsync(ToolParameters p, CancellationToken ct)
        {
            var selector = p.GetString("selector");
            var fullPage = p.GetBool("full_page", false);

            if (fullPage)
            {
                // Capture full page screenshot and use OCR
                var png = await _gui.CaptureScreenAsync(null, ct);
                if (png.Length == 0)
                    return ToolResult.Failure("Failed to capture screen for text extraction.");

                var base64Full = Convert.ToBase64String(png);
                return ToolResult.Ok($"Captured full page ({png.Length} bytes). Use screen_ocr tool for text extraction.", $"base64_png={base64Full}");
            }

            if (string.IsNullOrWhiteSpace(selector))
                return ToolResult.Failure("Missing 'selector' parameter for extract_text (or set full_page=true).");

            var element = await _gui.FindElementAsync(selector, null, null, ct);
            if (element == null)
                return ToolResult.Failure($"Element not found: {selector}");

            var elementPng = await _gui.CaptureElementAsync(element.Name, ct);
            if (elementPng.Length == 0)
                return ToolResult.Failure("Failed to capture element.");

            var base64Element = Convert.ToBase64String(elementPng);
            return ToolResult.Ok($"Captured element: {selector} ({elementPng.Length} bytes). Use screen_ocr tool for text extraction.", $"base64_png={base64Element}");
        }

        private async Task<ToolResult> ExecuteExtractLinksAsync(ToolParameters p, CancellationToken ct)
        {
            // For link extraction, we'd need more sophisticated DOM access
            // This is a placeholder that captures the page for analysis
            var png = await _gui.CaptureScreenAsync(null, ct);
            if (png.Length == 0)
                return ToolResult.Failure("Failed to capture screen.");

            var base64 = Convert.ToBase64String(png);
            return ToolResult.Ok("Captured page for link extraction. Use screen_analyze tool with vision model to extract links.", $"base64_png={base64}");
        }

        private async Task<ToolResult> ExecuteWaitForAsync(ToolParameters p, CancellationToken ct)
        {
            var selector = p.GetString("selector");
            var timeoutMs = p.GetInt("timeout_ms", 10000);
            if (string.IsNullOrWhiteSpace(selector))
                return ToolResult.Failure("Missing 'selector' parameter for wait_for.");

            var ok = await _gui.WaitForElementAsync(selector, TimeSpan.FromMilliseconds(timeoutMs), ct);
            return ok ? ToolResult.Ok($"Element appeared: {selector}") : ToolResult.Failure($"Element did not appear within {timeoutMs}ms: {selector}");
        }

        private async Task<ToolResult> ExecuteScreenshotAsync(ToolParameters p, CancellationToken ct)
        {
            var x = p.GetInt("x");
            var y = p.GetInt("y");
            var w = p.GetInt("width");
            var h = p.GetInt("height");

            ScreenRegion? region = null;
            if (w > 0 && h > 0)
            {
                region = new ScreenRegion { X = x, Y = y, Width = w, Height = h };
            }

            var png = await _gui.CaptureScreenAsync(region, ct);
            if (png.Length == 0)
                return ToolResult.Failure("Screenshot failed.");

            var base64 = Convert.ToBase64String(png);
            return ToolResult.Ok($"Screenshot captured ({png.Length} bytes).", $"base64_png={base64}");
        }

        private async Task<ToolResult> ExecuteCloseAsync(ToolParameters p, CancellationToken ct)
        {
            var browser = p.GetString("browser", "chrome");
            var elements = await _gui.GetAllElementsAsync(ct);
            var browserWindow = elements.FirstOrDefault(e => e.Name.Contains(browser, StringComparison.OrdinalIgnoreCase));

            if (browserWindow != null)
            {
                await _gui.SendKeysAsync("ALT+F4", ct);
                return ToolResult.Ok($"Closed {browser} window.");
            }

            return ToolResult.Failure($"No {browser} window found to close.");
        }

        private async Task<ToolResult> ExecuteFocusAsync(ToolParameters p, CancellationToken ct)
        {
            var browser = p.GetString("browser", "chrome");
            var elements = await _gui.GetAllElementsAsync(ct);
            var browserWindow = elements.FirstOrDefault(e => e.Name.Contains(browser, StringComparison.OrdinalIgnoreCase));

            if (browserWindow != null)
            {
                // Bring to foreground
                await _gui.ClickAtAsync(browserWindow.Bounds.X + 10, browserWindow.Bounds.Y + 10, ct);
                return ToolResult.Ok($"Brought {browser} to foreground.");
            }

            return ToolResult.Failure($"No {browser} window found.");
        }
    }

    /// <summary>
    /// Tool for running background automation tasks without blocking the UI.
    /// </summary>
    public sealed class BackgroundAutomationTool : AgentToolBase
    {
        private readonly AutonomousTaskExecutor _executor;
        private readonly IProgressReporter _progressReporter;

        public BackgroundAutomationTool(AutonomousTaskExecutor executor, IProgressReporter progressReporter)
            : base("background_task", "Run a complex automation task in the background while keeping Nova responsive. Parameters: objective (string), name (string, optional), priority (int, optional). Returns task ID for tracking progress.", ToolCategory.Automation, timeoutMs: 600_000)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
            _progressReporter = progressReporter ?? throw new ArgumentNullException(nameof(progressReporter));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var objective = p.GetString("objective");
            if (string.IsNullOrWhiteSpace(objective))
                return ToolResult.Failure("Missing required parameter 'objective'.");

            var name = p.GetString("name", "Background Task");
            var priority = p.GetInt("priority", 0);

            // Create the autonomous task
            var task = new AutonomousTask
            {
                Name = name,
                Objective = objective,
                Priority = priority
            };

            // Start execution in background (non-blocking)
            _ = Task.Run(async () =>
            {
                try
                {
                    var result = await _executor.ExecuteAsync(task, CancellationToken.None);
                    _progressReporter.ReportProgress(task.Id, $"Task completed: {result.Summary}", 100);
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, $"Background task {task.Id} failed");
                    _progressReporter.ReportProgress(task.Id, $"Task failed: {ex.Message}", 0);
                }
            }, CancellationToken.None);

            return ToolResult.Ok($"Background task '{name}' started. Use task_status with task_id to track progress.", $"Task ID: {task.Id}\nObjective: {objective}");
        }
    }

    /// <summary>
    /// Tool for managing windows - bring to foreground, minimize, etc.
    /// </summary>
    public sealed class WindowManagementTool : AgentToolBase
    {
        private readonly IGuiAutomation _gui;
        private readonly IActiveWindowService _windowService;

        public WindowManagementTool(IGuiAutomation gui, IActiveWindowService windowService)
            : base("window_manage", "Manage application windows. Parameters: action (string: show, hide, minimize, maximize, focus, list), target (string, window title or process name).", ToolCategory.SystemInfo, timeoutMs: 10_000)
        {
            _gui = gui ?? throw new ArgumentNullException(nameof(gui));
            _windowService = windowService ?? throw new ArgumentNullException(nameof(windowService));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            var target = p.GetString("target");
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action' parameter. Use: show, hide, minimize, maximize, focus, list");

            try
            {
                return action switch
                {
                    "show" => await ExecuteShowAsync(target, ct),
                    "hide" => await ExecuteHideAsync(target, ct),
                    "minimize" => await ExecuteMinimizeAsync(target, ct),
                    "maximize" => await ExecuteMaximizeAsync(target, ct),
                    "focus" => await ExecuteFocusAsync(target, ct),
                    "list" => await ExecuteListAsync(ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'.")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "window_manage tool");
                return ToolResult.Failure($"Window management failed: {ex.Message}");
            }
        }

        private async Task<ToolResult> ExecuteShowAsync(string? target, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(target))
                return ToolResult.Failure("Missing 'target' for show action.");

            var windows = _windowService.GetVisibleWindows();
            var window = windows.FirstOrDefault(w => 
                w.Title.Contains(target, StringComparison.OrdinalIgnoreCase) ||
                w.ProcessName.Contains(target, StringComparison.OrdinalIgnoreCase));

            if (window == null)
                return ToolResult.Failure($"No window found matching: {target}");

            var ok = await _windowService.BringToFrontAsync(window.Handle, ct);
            return ok ? ToolResult.Ok($"Brought '{window.Title}' to foreground.") : ToolResult.Failure($"Failed to bring '{target}' to front.");
        }

        private async Task<ToolResult> ExecuteHideAsync(string? target, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(target))
                return ToolResult.Failure("Missing 'target' for hide action.");

            var windows = _windowService.GetVisibleWindows();
            var window = windows.FirstOrDefault(w => 
                w.Title.Contains(target, StringComparison.OrdinalIgnoreCase) ||
                w.ProcessName.Contains(target, StringComparison.OrdinalIgnoreCase));

            if (window == null)
                return ToolResult.Failure($"No window found matching: {target}");

            // Minimize to hide
            var ok = await _gui.SendKeysAsync("WIN+DOWN", ct); // Win+Down minimizes
            return ok ? ToolResult.Ok($"Minimized '{window.Title}'.") : ToolResult.Failure($"Failed to minimize '{target}'.");
        }

        private async Task<ToolResult> ExecuteMinimizeAsync(string? target, CancellationToken ct)
        {
            return await ExecuteHideAsync(target, ct);
        }

        private async Task<ToolResult> ExecuteMaximizeAsync(string? target, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(target))
                return ToolResult.Failure("Missing 'target' for maximize action.");

            var windows = _windowService.GetVisibleWindows();
            var window = windows.FirstOrDefault(w => 
                w.Title.Contains(target, StringComparison.OrdinalIgnoreCase) ||
                w.ProcessName.Contains(target, StringComparison.OrdinalIgnoreCase));

            if (window == null)
                return ToolResult.Failure($"No window found matching: {target}");

            var ok = await _gui.SendKeysAsync("WIN+UP", ct); // Win+Up maximizes
            return ok ? ToolResult.Ok($"Maximized '{window.Title}'.") : ToolResult.Failure($"Failed to maximize '{target}'.");
        }

        private async Task<ToolResult> ExecuteFocusAsync(string? target, CancellationToken ct)
        {
            return await ExecuteShowAsync(target, ct);
        }

        private async Task<ToolResult> ExecuteListAsync(CancellationToken ct)
        {
            var windows = _windowService.GetVisibleWindows()
                .Where(w => !string.IsNullOrWhiteSpace(w.Title))
                .Select(w => $"- {w.Title} [{w.ProcessName}] (PID: {w.ProcessId})")
                .Take(50)
                .ToList();

            if (windows.Count == 0)
                return ToolResult.Ok("No visible windows found.");

            return ToolResult.Ok($"Visible windows ({windows.Count}):", string.Join("\n", windows));
        }
    }

    /// <summary>
    /// Tool for submitting tasks to the parallel task manager.
    /// </summary>
    public sealed class ParallelTaskSubmitTool : AgentToolBase
    {
        private readonly ParallelTaskManager _manager;

        public ParallelTaskSubmitTool(ParallelTaskManager manager)
            : base(
                "parallel_task_submit",
                "Submit a task for parallel execution. Parameters: name (string), objective (string), priority (int, optional), dependencies (string[], optional - task IDs), resources (object, optional). Returns task ID.",
                ToolCategory.Automation,
                requiresConfirmation: false,
                timeoutMs: 10_000,
                resourceRequirements: new TaskResourceRequirements { SharedResources = TaskResource.Network })
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var name = p.GetString("name");
            var objective = p.GetString("objective");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(objective))
                return ToolResult.Failure("Missing required parameters 'name' and 'objective'.");

            var priority = p.GetInt("priority", 0);
            var depStrings = p.GetStringArray("dependencies");
            var dependencies = new List<Guid>();
            foreach (var ds in depStrings)
            {
                if (Guid.TryParse(ds, out var id))
                    dependencies.Add(id);
            }

            var resources = new TaskResourceRequirements();
            var resourceObj = p.GetObject("resources");
            if (resourceObj != null)
            {
                // Parse resource requirements from object
                if (resourceObj.TryGetValue("exclusive", out var exc))
                {
                    var excList = exc as List<object> ?? (exc as System.Collections.IEnumerable)?.Cast<object>().ToList();
                    if (excList != null)
                    {
                        foreach (var item in excList)
                        {
                            if (Enum.TryParse<TaskResource>(item?.ToString(), out var r))
                                resources.ExclusiveResources |= r;
                        }
                    }
                }
                if (resourceObj.TryGetValue("shared", out var shr))
                {
                    var shrList = shr as List<object> ?? (shr as System.Collections.IEnumerable)?.Cast<object>().ToList();
                    if (shrList != null)
                    {
                        foreach (var item in shrList)
                        {
                            if (Enum.TryParse<TaskResource>(item?.ToString(), out var r))
                                resources.SharedResources |= r;
                        }
                    }
                }
                if (resourceObj.TryGetValue("file_paths", out var fps))
                {
                    var fpsList = fps as List<object> ?? (fps as System.Collections.IEnumerable)?.Cast<object>().ToList();
                    if (fpsList != null)
                    {
                        foreach (var item in fpsList)
                            resources.FilePaths.Add(item?.ToString() ?? "");
                    }
                }
            }

            var taskId = await _manager.SubmitTaskAsync(name, objective, resources, dependencies, priority, ct);
            return ToolResult.Ok($"Task '{name}' submitted for parallel execution.", $"Task ID: {taskId}");
        }
    }

    /// <summary>
    /// Tool for controlling parallel tasks (cancel, pause, resume).
    /// </summary>
    public sealed class ParallelTaskControlTool : AgentToolBase
    {
        private readonly ParallelTaskManager _manager;

        public ParallelTaskControlTool(ParallelTaskManager manager)
            : base(
                "parallel_task_control",
                "Control a parallel task. Parameters: task_id (string), action (string: cancel, pause, resume).",
                ToolCategory.Automation,
                requiresConfirmation: true,
                timeoutMs: 10_000,
                resourceRequirements: new TaskResourceRequirements())
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var taskIdStr = p.GetString("task_id");
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(taskIdStr) || !Guid.TryParse(taskIdStr, out var taskId))
                return ToolResult.Failure("Missing or invalid 'task_id' parameter.");
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action' parameter. Use: cancel, pause, resume.");

            return action switch
            {
                "cancel" => _manager.CancelTask(taskId)
                    ? ToolResult.Ok($"Task {taskId} cancelled.")
                    : ToolResult.Failure($"Task {taskId} not found or not cancellable."),
                "pause" => _manager.PauseTask(taskId)
                    ? ToolResult.Ok($"Task {taskId} paused.")
                    : ToolResult.Failure($"Task {taskId} not found or not pausable."),
                "resume" => _manager.ResumeTask(taskId)
                    ? ToolResult.Ok($"Task {taskId} resumed.")
                    : ToolResult.Failure($"Task {taskId} not found or not resumable."),
                _ => ToolResult.Failure($"Unknown action '{action}'. Use: cancel, pause, resume.")
            };
        }
    }

    /// <summary>
    /// Tool for querying parallel task status.
    /// </summary>
    public sealed class ParallelTaskStatusTool : AgentToolBase
    {
        private readonly ParallelTaskManager _manager;

        public ParallelTaskStatusTool(ParallelTaskManager manager)
            : base(
                "parallel_task_status",
                "Get status of parallel tasks. Parameters: task_id (string, optional - if omitted, lists all).",
                ToolCategory.Automation,
                timeoutMs: 10_000,
                resourceRequirements: new TaskResourceRequirements())
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var taskIdStr = p.GetString("task_id");
            if (!string.IsNullOrWhiteSpace(taskIdStr) && Guid.TryParse(taskIdStr, out var taskId))
            {
                var status = _manager.GetTaskStatus(taskId);
                if (status == null)
                    return ToolResult.Failure($"Task {taskId} not found.");

                var lines = new List<string>
                {
                    $"Task: {status.Name}",
                    $"Objective: {status.Objective}",
                    $"Status: {status.Status}",
                    $"Progress: {status.ProgressPercent:F1}%",
                    $"Current Step: {status.CurrentStep}",
                    $"Priority: {status.Priority}",
                    $"Paused: {status.IsPaused}",
                };

                if (status.StartedAtUtc.HasValue)
                    lines.Add($"Started: {status.StartedAtUtc:yyyy-MM-dd HH:mm:ss}");
                if (status.CompletedAtUtc.HasValue)
                    lines.Add($"Completed: {status.CompletedAtUtc:yyyy-MM-dd HH:mm:ss}");
                if (!string.IsNullOrWhiteSpace(status.LastError))
                    lines.Add($"Error: {status.LastError}");
                if (status.Dependencies.Count > 0)
                    lines.Add($"Dependencies: {string.Join(", ", status.Dependencies)}");

                return ToolResult.Ok($"Task status: {status.Status}", string.Join("\n", lines));
            }

            // List all tasks
            var allTasks = _manager.GetAllTaskStatus();
            if (allTasks.Count == 0)
                return ToolResult.Ok("No active tasks.");

            var allLines = new List<string> { $"Active tasks: {allTasks.Count}" };
            foreach (var t in allTasks)
            {
                allLines.Add($"  {t.TaskId}: {t.Name} [{t.Status}] - {t.ProgressPercent:F1}% {(t.IsPaused ? "(paused)" : "")}");
            }

            return ToolResult.Ok($"Found {allTasks.Count} task(s)", string.Join("\n", allLines));
        }
    }

    /// <summary>
    /// Tool for querying resource locks.
    /// </summary>
    public sealed class ParallelTaskResourceTool : AgentToolBase
    {
        private readonly ParallelTaskManager _manager;

        public ParallelTaskResourceTool(ParallelTaskManager manager)
            : base(
                "parallel_task_resources",
                "View current resource locks. No parameters required.",
                ToolCategory.SystemInfo,
                timeoutMs: 5_000,
                resourceRequirements: new TaskResourceRequirements())
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var locks = _manager.GetResourceLocks();
            var lines = new List<string> { "Resource Locks:" };

            foreach (var kvp in locks)
            {
                var resource = kvp.Key;
                var holder = kvp.Value;
                if (holder.HasValue)
                {
                    var taskInfo = _manager.GetTaskStatus(holder.Value);
                    lines.Add($"  {resource}: Held by {taskInfo?.Name ?? "unknown"} ({holder})");
                }
                else
                {
                    lines.Add($"  {resource}: Free");
                }
            }

            return ToolResult.Ok("Resource lock status", string.Join("\n", lines));
        }
    }

    /// <summary>
    /// Tool for creating composite tasks with subtasks.
    /// </summary>
    public sealed class ParallelCompositeTaskTool : AgentToolBase
    {
        private readonly ParallelTaskManager _manager;

        public ParallelCompositeTaskTool(ParallelTaskManager manager)
            : base(
                "parallel_composite_task",
                "Create a composite task with subtasks. Parameters: name (string), objective (string), subtasks (array of objects with name, objective, priority, dependencies, resources). Returns parent task ID.",
                ToolCategory.Automation,
                requiresConfirmation: false,
                timeoutMs: 10_000,
                resourceRequirements: new TaskResourceRequirements { SharedResources = TaskResource.Network })
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var name = p.GetString("name");
            var objective = p.GetString("objective");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(objective))
                return ToolResult.Failure("Missing required parameters 'name' and 'objective'.");

            var subtasksJson = p.GetObject("subtasks");
            var subtasks = new List<SubtaskDefinition>();

            if (subtasksJson != null && subtasksJson.TryGetValue("subtasks", out var arrObj))
            {
                var arrList = arrObj as List<object> ?? (arrObj as System.Collections.IEnumerable)?.Cast<object>().ToList();
                if (arrList != null)
                {
                    for (int i = 0; i < arrList.Count; i++)
                    {
                        var item = arrList[i] as Dictionary<string, object?>;
                        if (item == null) continue;

                        var sub = new SubtaskDefinition
                        {
                            Name = item.TryGetValue("name", out var n) ? n?.ToString() ?? "" : "",
                            Objective = item.TryGetValue("objective", out var obj) ? obj?.ToString() ?? "" : "",
                            Priority = item.TryGetValue("priority", out var pr) && pr is int pval ? pval : 0,
                        };

                        if (item.TryGetValue("dependencies", out var depObj))
                        {
                            var depList = depObj as List<object> ?? (depObj as System.Collections.IEnumerable)?.Cast<object>().ToList();
                            if (depList != null)
                            {
                                sub.Dependencies = depList.Select(d => d is int di ? di : int.TryParse(d?.ToString(), out var dv) ? dv : 0).ToList();
                            }
                        }

                        if (item.TryGetValue("resources", out var resObj))
                        {
                            sub.Resources = new TaskResourceRequirements();
                            // Parse similar to above...
                        }

                        subtasks.Add(sub);
                    }
                }
            }

            if (subtasks.Count == 0)
                return ToolResult.Failure("At least one subtask is required.");

            var parentId = await _manager.SubmitCompositeTaskAsync(name, objective, subtasks, priority: p.GetInt("priority", 0), ct: ct);
            return ToolResult.Ok($"Composite task '{name}' created with {subtasks.Count} subtasks.", $"Parent Task ID: {parentId}");
        }
    }
}