using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Real web-search via the DuckDuckGo HTML endpoint. No API
    /// key, no signup, no tracking. Returns the top N titles and
    /// URLs (with a one-line summary each when one can be
    /// extracted) so the agent can either quote them in its reply
    /// or hand the URLs to a follow-up <c>browser_open</c> call.
    ///
    /// Why not the official DuckDuckGo API? It requires a key
    /// and is rate-limited; the HTML endpoint is plenty for a
    /// personal agent and degrades gracefully on rate-limit
    /// responses (the parser just returns whatever it can find).
    /// </summary>
    public sealed class DeepSearchTool : AgentToolBase
    {
        private static readonly HttpClient _http = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        private const string SearchUrl = "https://html.duckduckgo.com/html/?q={0}";

        public DeepSearchTool()
            : base(
                "web_search",
                "Search the web (DuckDuckGo, no key required). Parameters: query (string), max (int, default 5, max 10). Returns a list of {title, url, snippet}.",
                ToolCategory.Research,
                timeoutMs: 20_000)
        { }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var query = p.GetString("query");
            if (string.IsNullOrWhiteSpace(query))
            {
                return ToolResult.Failure("Missing 'query'.");
            }

            var max = Math.Clamp(p.GetInt("max", 5), 1, 10);

            try
            {
                var url = string.Format(SearchUrl, Uri.EscapeDataString(query));
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Nova/1.0");
                request.Headers.Add("Accept", "text/html,application/xhtml+xml");
                request.Headers.Add("Accept-Language", "en-US,en;q=0.9");

                using var response = await _http.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    return ToolResult.Failure($"Search engine returned HTTP {(int)response.StatusCode}.");
                }

                var html = await response.Content.ReadAsStringAsync(ct);
                var results = ParseResults(html, max);

                if (results.Count == 0)
                {
                    return ToolResult.Ok($"No results for \"{query}\".");
                }

                var lines = results.Select((r, i) =>
                    $"{i + 1}. {r.Title}\n   {r.Url}" +
                    (string.IsNullOrWhiteSpace(r.Snippet) ? string.Empty : $"\n   {r.Snippet}"));
                var summary = $"{results.Count} result(s) for \"{query}\".\n" + string.Join("\n", lines);
                return ToolResult.Ok(summary, string.Join("\n", results.Select(r => $"{r.Title} | {r.Url}")));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "web_search tool");
                return ToolResult.Failure($"Search failed: {ex.Message}");
            }
        }

        private sealed class SearchResult
        {
            public string Title { get; set; } = string.Empty;
            public string Url { get; set; } = string.Empty;
            public string Snippet { get; set; } = string.Empty;
        }

        /// <summary>
        /// Parses the DuckDuckGo HTML results page. The page is
        /// intentionally simple — each organic result is an
        /// &lt;a class="result__a"&gt; with a &lt;td class="result__snippet"&gt;
        /// next to it. We rely on those stable class names rather
        /// than the page layout.
        /// </summary>
        private static List<SearchResult> ParseResults(string html, int max)
        {
            var results = new List<SearchResult>();

            // Match the result anchor and its surrounding context
            // (so we can also pick up the snippet that lives in
            // a sibling <td>). Pattern is intentionally forgiving
            // about whitespace.
            var pattern = new Regex(
                @"<a[^>]*class=""result__a""[^>]*href=""(?<url>[^""]+)""[^>]*>(?<title>.*?)</a>.*?<a[^>]*class=""result__snippet""[^>]*>(?<snippet>.*?)</a>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            foreach (Match m in pattern.Matches(html))
            {
                var url = HtmlDecode(m.Groups["url"].Value);
                // DuckDuckGo wraps outbound links in a redirector;
                // strip it so the agent can hand a clean URL to
                // the browser.
                url = ExtractRealUrl(url);
                if (string.IsNullOrWhiteSpace(url)) continue;

                var title = StripTags(HtmlDecode(m.Groups["title"].Value)).Trim();
                var snippet = StripTags(HtmlDecode(m.Groups["snippet"].Value)).Trim();
                if (string.IsNullOrWhiteSpace(title)) continue;

                results.Add(new SearchResult { Title = title, Url = url, Snippet = snippet });
                if (results.Count >= max) break;
            }

            return results;
        }

        private static string ExtractRealUrl(string wrapped)
        {
            if (string.IsNullOrWhiteSpace(wrapped)) return string.Empty;
            // DDG's redirector is //duckduckgo.com/l/?uddg=<encoded url>
            var idx = wrapped.IndexOf("uddg=", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return wrapped;
            var start = idx + 5;
            var amp = wrapped.IndexOf('&', start);
            var encoded = amp < 0 ? wrapped[start..] : wrapped[start..amp];
            try
            {
                return Uri.UnescapeDataString(encoded);
            }
            catch
            {
                return wrapped;
            }
        }

        private static string StripTags(string s) =>
            string.IsNullOrEmpty(s) ? s : Regex.Replace(s, "<.*?>", string.Empty).Trim();

        private static string HtmlDecode(string s) =>
            string.IsNullOrEmpty(s) ? s : HttpUtility.HtmlDecode(s);
    }
}
