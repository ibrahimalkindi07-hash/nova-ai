using System;
using System.Collections.Generic;
using System.Diagnostics;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Browser
{
    /// <summary>
    /// Opens web content in an actual browser — used only when the
    /// person explicitly names a platform ("...in Chrome", "...in the
    /// browser"); anything without that opens as an Nova widget
    /// instead (see IWidgetLauncher / WidgetHost). Deliberately does
    /// nothing beyond launching a URL — no window control, no page
    /// interaction, no scripting. That is Automation / Windows Control
    /// territory, not this.
    /// </summary>
    public class BrowserLauncher : IBrowserLauncher
    {
        private static readonly Dictionary<string, string> KnownTopics = new(StringComparer.OrdinalIgnoreCase)
        {
            ["news"] = "https://news.google.com",
            ["the news"] = "https://news.google.com",
            ["headlines"] = "https://news.google.com",
            ["weather"] = "https://weather.com",
            ["calendar"] = "https://calendar.google.com",
            ["my calendar"] = "https://calendar.google.com",
            ["music"] = "https://open.spotify.com",
        };

        public string ResolveUrlForTopic(string topic)
        {
            var key = (topic ?? string.Empty).Trim();
            if (key.Length > 0 && KnownTopics.TryGetValue(key, out var url))
            {
                return url;
            }

            // No specific mapping — a search is still a reasonable, honest
            // destination rather than guessing at a site that may not exist.
            return $"https://www.google.com/search?q={Uri.EscapeDataString(key)}";
        }

        public bool OpenUrl(string url, string? preferredBrowser = null)
        {
            if (!string.IsNullOrWhiteSpace(preferredBrowser))
            {
                try
                {
                    // Relies on Windows resolving the browser's registered
                    // App Path (true for a standard Chrome/Edge/Firefox
                    // install) rather than assuming an install location.
                    Process.Start(new ProcessStartInfo(preferredBrowser, url) { UseShellExecute = true });
                    Logger.LogInfo($"Opened {preferredBrowser} to: {url}");
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning($"Couldn't launch '{preferredBrowser}' directly ({ex.Message}); falling back to the default browser.");
                }
            }

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                Logger.LogInfo($"Opened default browser to: {url}");
                return true;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"Opening browser to {url}");
                return false;
            }
        }
    }
}
