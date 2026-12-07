namespace Nova.Core
{
    /// <summary>
    /// Contract for opening web content in an actual browser — the path
    /// used only when the person explicitly names a platform ("...in
    /// Chrome", "...in the browser"). Everything else stays inside
    /// Nova as a widget (see IWidgetLauncher) instead.
    /// </summary>
    public interface IBrowserLauncher
    {
        /// <summary>Maps a bare topic ("news") to a reasonable URL to open for it.</summary>
        string ResolveUrlForTopic(string topic);

        /// <summary>
        /// Opens a URL. If preferredBrowser is given, tries launching
        /// that browser by name first, falling back to the system's
        /// default browser if it can't be found. Returns whether a
        /// launch was successfully started.
        /// </summary>
        bool OpenUrl(string url, string? preferredBrowser = null);
    }
}
