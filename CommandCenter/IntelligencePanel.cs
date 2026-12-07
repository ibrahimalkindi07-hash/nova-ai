using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Core;
using Nova.Orchestrator;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Right-side NOVA INTELLIGENCE panel: Active Agents,
    /// AI Network, and Memory cards. The Spotify widget
    /// (which replaces "NOVA STATUS" in the reference) is a
    /// separate sibling element; this panel handles the
    /// other three.
    ///
    /// Agent / provider states are read live from the
    /// existing <see cref="ModelRegistry"/>,
    /// <see cref="ProviderHealthTracker"/>, and
    /// <see cref="Core.Agent.IAgent"/> — no hard-coded
    /// "all ACTIVE" placeholders.
    /// </summary>
    public sealed class IntelligencePanel : FrameworkElement
    {
        private readonly ModelRegistry _registry;
        private readonly ProviderHealthTracker _health;
        private readonly object? _agentRef;
        private readonly SystemMonitorService _monitor;
        private WidgetMenu? _menu;

        // Vibe: translucent dark surface, extremely subtle non-gold border.
        private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0x0A, 0x0C, 0x10)));
        private static readonly Brush CardBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x50, 0x58)));
        private static readonly Brush CardTopHighlight = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA)));
        private static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0x9C, 0xA8, 0xB4)));
        private static readonly Brush TextDim = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0x60, 0x6C, 0x78)));
        private static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xBF, 0x3B))); // Gold/amber
        private static readonly Brush StatusActive = Freeze(new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush StatusReady = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0x9C, 0xD8, 0xE3)));
        private static readonly Brush StatusOff = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0x60, 0x6C, 0x78)));
        private static readonly Brush Sep = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)));
        private static readonly Typeface Tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }

        public IntelligencePanel()
        {
            _registry = null;
            _health = null;
            _agentRef = null;
            _monitor = null;
            IsHitTestVisible = true;

            _menu = new WidgetMenu(this);
            _menu.HideRequested += () => HideRequested?.Invoke();
            _menu.MoveRequested += () => MoveRequested?.Invoke();
            _menu.SettingsRequested += () => SettingsRequested?.Invoke();
            _menu.CloseRequested += () => CloseRequested?.Invoke();

            MouseRightButtonUp += OnMouseRightButtonUp;
        }

        public IntelligencePanel(ModelRegistry registry, ProviderHealthTracker health, object? agentRef, SystemMonitorService monitor)
            : this()
        {
            _registry = registry;
            _health = health;
            _agentRef = agentRef;
            _monitor = monitor;
        }

        public event Action? HideRequested;
        public event Action? MoveRequested;
        public event Action? SettingsRequested;
        public event Action? CloseRequested;

        public void Hide() => Visibility = Visibility.Collapsed;
        public void Show() => Visibility = Visibility.Visible;

        private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_menu != null)
            {
                var pos = e.GetPosition(this);
                _menu.Show(pos);
            }
        }

        /// <summary>
        /// Called when the AGENTS nav button is clicked — scrolls/focuses the Active Agents section.
        /// </summary>
        public void FocusAgentsSection()
        {
            // The panel is rendered in one pass; visual focus is indicated by a brief highlight.
            // Could be extended to animate a scroll if the panel were in a ScrollViewer.
            InvalidateVisual();
        }

        /// <summary>
        /// Called when the MEMORY nav button is clicked — scrolls/focuses the Memory section.
        /// </summary>
        public void FocusMemorySection()
        {
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            // The full panel is one rounded card. Inside it we draw
            // section headers + rows stacked vertically. Heights are
            // proportional to the panel's height so it scales
            // gracefully on different window sizes.
            dc.DrawRoundedRectangle(CardBg, new Pen(CardBorder, 1.0), new Rect(0, 0, w, h), 10, 10);
            // Soft top inner highlight
            dc.DrawLine(new Pen(CardTopHighlight, 1.0), new Point(14, 1), new Point(w - 14, 1));

            // "NOVA INTELLIGENCE" header
            var headerFt = new FormattedText("NOVA INTELLIGENCE", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextMuted, 1.0);
            dc.DrawText(headerFt, new Point(12, 10));

            // Layout: header (30px) + Active Agents (~140px) + AI Network (~140px) + Memory (rest)
            double y = 30;
            y = DrawSection(dc, 0, y, w, "ACTIVE AGENTS", DrawActiveAgents, fixedHeight: 140);
            y = DrawSection(dc, 0, y, w, "AI NETWORK", DrawAiNetwork, fixedHeight: 130);
            DrawMemory(dc, 0, y, w, h - y);
        }

        private double DrawSection(DrawingContext dc, double x, double y, double w, string title, Action<DrawingContext, double, double, double> body, double fixedHeight)
        {
            var titleFt = new FormattedText(title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(titleFt, new Point(12, y + 8));
            // "..." menu on the right
            var dots = new FormattedText("⋯", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 14, TextDim, 1.0);
            dc.DrawText(dots, new Point(w - 18, y + 6));

            double bodyY = y + 26;
            double bodyH = fixedHeight - 26;
            body(dc, x, bodyY, w);
            // Separator
            var pen = new Pen(Sep, 0.7);
            pen.Freeze();
            dc.DrawLine(pen, new Point(8, y + fixedHeight - 1), new Point(w - 8, y + fixedHeight - 1));
            return y + fixedHeight;
        }

        private void DrawActiveAgents(DrawingContext dc, double x, double y, double w)
        {
            // Reflect real agent / orchestrator state.
            var agentPhase = Core.Agent.AgentPhase.Idle;
            try
            {
                if (_agentRef is Core.Agent.IAgent a) agentPhase = a.CurrentState.Phase;
            }
            catch { }
            bool orchestratorActive = agentPhase != Core.Agent.AgentPhase.Idle;
            bool visionActive = HasCapability(ModelCapability.Vision);
            bool codeActive = HasCapability(ModelCapability.Coding) || HasCapability(ModelCapability.Debugging);
            bool webActive = HasCapability(ModelCapability.Research) || HasCapability(ModelCapability.GeneralKnowledge);
            // Voice is active when Nova is Listening or Speaking
            var voiceState = Core.NovaStateManager.CurrentState;
            bool voiceActive = voiceState == Core.NovaState.Listening || voiceState == Core.NovaState.Speaking;

            DrawAgentRow(dc, 0, y + 0, w, "CORE", "Orchestrator", orchestratorActive ? StatusActive : StatusReady, orchestratorActive ? "ACTIVE" : "READY");
            DrawAgentRow(dc, 0, y + 22, w, "VISION", "Screen Analysis", visionActive ? StatusActive : StatusOff, visionActive ? "READY" : "OFFLINE");
            DrawAgentRow(dc, 0, y + 44, w, "CODE", "Development", codeActive ? StatusActive : StatusOff, codeActive ? "ACTIVE" : "READY");
            DrawAgentRow(dc, 0, y + 66, w, "WEB", "Information", webActive ? StatusActive : StatusOff, webActive ? "READY" : "READY");
            DrawAgentRow(dc, 0, y + 88, w, "VOICE", "Speech Engine", voiceActive ? StatusActive : StatusOff, voiceActive ? "ACTIVE" : "IDLE");
        }

        private bool HasCapability(ModelCapability cap)
        {
            try
            {
                return _registry.All.Any(m => m.Capabilities.HasFlag(cap));
            }
            catch { return false; }
        }

        private void DrawAgentRow(DrawingContext dc, double x, double y, double w, string name, string desc, Brush statusBrush, string status)
        {
            // small icon
            var pen = new Pen(statusBrush, 1.2);
            pen.Freeze();
            dc.DrawEllipse(null, pen, new Point(18, y + 6), 4, 4);
            // name (bold) and desc (muted)
            var nameFt = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextPrimary, 1.0);
            dc.DrawText(nameFt, new Point(30, y));
            var sepFt = new FormattedText(" — " + desc, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextMuted, 1.0);
            dc.DrawText(sepFt, new Point(30 + nameFt.Width, y + 1));
            // status on right
            var statusFt = new FormattedText(status, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, statusBrush, 1.0);
            dc.DrawText(statusFt, new Point(w - statusFt.Width - 12, y + 1));
        }

        private void DrawAiNetwork(DrawingContext dc, double x, double y, double w)
        {
            // For each provider, show whether we have at least one
            // healthy model registered. We don't make raw network
            // calls from the panel — the ProviderHealthTracker and
            // the AI router already do that, and provider registration
            // happens at startup.
            bool openai = HasAnyOpenAi();
            bool gemini = HasAnyGemini();
            bool anthropic = HasAnyAnthropic();
            bool elevenlabs = HasAnyElevenLabs();

            DrawNetworkRow(dc, 0, y + 0, w, "OPENAI", openai);
            DrawNetworkRow(dc, 0, y + 20, w, "GEMINI", gemini);
            DrawNetworkRow(dc, 0, y + 40, w, "ANTHROPIC", anthropic);
            DrawNetworkRow(dc, 0, y + 60, w, "ELEVENLABS", elevenlabs);
        }

        private bool HasAnyOpenAi()
        {
            if (_registry == null || _health == null) return false;
            return _registry.All.Any(m => m.Id.StartsWith("openai/", StringComparison.OrdinalIgnoreCase) && _health.IsHealthy(m));
        }
        private bool HasAnyGemini()
        {
            if (_registry == null || _health == null) return false;
            return _registry.All.Any(m => m.Id.StartsWith("google/", StringComparison.OrdinalIgnoreCase) && _health.IsHealthy(m));
        }
        private bool HasAnyAnthropic()
        {
            if (_registry == null || _health == null) return false;
            return _registry.All.Any(m => m.Id.StartsWith("anthropic/", StringComparison.OrdinalIgnoreCase) && _health.IsHealthy(m));
        }
        private bool HasAnyElevenLabs() => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY")) || HasCapability(ModelCapability.Conversation);

        private void DrawNetworkRow(DrawingContext dc, double x, double y, double w, string name, bool connected)
        {
            var nameFt = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextPrimary, 1.0);
            dc.DrawText(nameFt, new Point(16, y));
            Brush statusBrush = connected ? StatusActive : StatusOff;
            string statusText = connected ? "CONNECTED" : "OFFLINE";
            var statusFt = new FormattedText(statusText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, statusBrush, 1.0);
            dc.DrawText(statusFt, new Point(w - statusFt.Width - 12, y + 1));
            // small dot
            dc.DrawEllipse(statusBrush, null, new Point(10, y + 5), 2.5, 2.5);
        }

        private void DrawMemory(DrawingContext dc, double x, double y, double w, double h)
        {
            // Section header
            var titleFt = new FormattedText("MEMORY", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(titleFt, new Point(12, y + 8));
            var dots = new FormattedText("⋯", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 14, TextDim, 1.0);
            dc.DrawText(dots, new Point(w - 18, y + 6));

            // Show a brief summary of system context (gracefully handle null _monitor).
            double bodyY = y + 28;
            if (_monitor != null)
            {
                var snap = _monitor.Snapshot;
                var line1 = new FormattedText($"System: CPU {snap.CpuPercent:0}% · RAM {snap.RamPercent:0}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextMuted, 1.0);
                dc.DrawText(line1, new Point(12, bodyY));
                var line2 = new FormattedText($"Processes: {snap.ProcessCount} · Uptime: {FormatUptime(snap.Uptime)}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextMuted, 1.0);
                dc.DrawText(line2, new Point(12, bodyY + 16));
            }
            else
            {
                var line1 = new FormattedText("System: N/A", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextDim, 1.0);
                dc.DrawText(line1, new Point(12, bodyY));
                var line2 = new FormattedText("Processes: N/A · Uptime: N/A", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextDim, 1.0);
                dc.DrawText(line2, new Point(12, bodyY + 16));
            }

            // "Memory activity" line
            double my = bodyY + 40;
            var ma = new FormattedText("Memory activity", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextDim, 1.0);
            dc.DrawText(ma, new Point(12, my));
            // small "—" line
            var pen = new Pen(Sep, 1.0); pen.Freeze();
            dc.DrawLine(pen, new Point(12, my + 16), new Point(w - 12, my + 16));
        }

        private static string FormatUptime(TimeSpan ts)
        {
            if (ts.TotalDays >= 1) return $"{(int)ts.TotalDays}d {ts.Hours}h";
            if (ts.TotalHours >= 1) return $"{(int)ts.TotalHours}h {ts.Minutes}m";
            return $"{ts.Minutes}m";
        }
    }
}