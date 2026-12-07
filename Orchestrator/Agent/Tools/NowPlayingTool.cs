using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Returns the title of the foreground window. Spotify, the
    /// Windows Media Player, browsers playing audio, and most
    /// other media apps put the current track / episode / tab
    /// name into the window title — so this is a cheap, zero-
    /// dependency "what's playing?" detector that works for the
    /// common case without needing the WinRT SMTC surface (which
    /// would add a heavy NuGet dep just for one tiny feature).
    /// </summary>
    public sealed class NowPlayingTool : AgentToolBase
    {
        public NowPlayingTool()
            : base(
                "now_playing",
                "Return the title of the currently-focused window. Spotify and most other media players put the current track / episode in the window title, so this answers 'what's playing?' without extra dependencies.",
                ToolCategory.SystemInfo,
                timeoutMs: 3_000)
        { }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            try
            {
                var title = GetForegroundWindowTitle();
                var process = GetForegroundProcessName();
                var summary = string.IsNullOrWhiteSpace(title)
                    ? "No foreground window."
                    : $"Foreground: {process} — \"{title}\"";
                return Task.FromResult(ToolResult.Ok(summary, $"title={title}; process={process}"));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "now_playing tool");
                return Task.FromResult(ToolResult.Failure($"Couldn't read the foreground window: {ex.Message}"));
            }
        }

        private static string GetForegroundWindowTitle()
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return string.Empty;
            var length = GetWindowTextLength(hwnd);
            if (length == 0) return string.Empty;
            var sb = new StringBuilder(length + 1);
            GetWindowText(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static string GetForegroundProcessName()
        {
            try
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return string.Empty;
                GetWindowThreadProcessId(hwnd, out var pid);
                if (pid == 0) return string.Empty;
                using var p = Process.GetProcessById((int)pid);
                return p.ProcessName;
            }
            catch
            {
                return string.Empty;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    }
}
