using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Orchestrator;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class DuckDuckGoSearchEngine : ISearchEngine
    {
        private static readonly HttpClient _httpClient = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        private const string SearchUrl = "https://html.duckduckgo.com/html/?q={0}";

        public string EngineName => "DuckDuckGo";

        public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(string query, int maxResults = 10, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(query))
                return Array.Empty<WebSearchResult>();

            var results = new List<WebSearchResult>();

            try
            {
                var url = string.Format(SearchUrl, Uri.EscapeDataString(query));
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Nova/1.0");
                request.Headers.Add("Accept", "text/html,application/xhtml+xml");
                request.Headers.Add("Accept-Language", "en-US,en;q=0.9");

                using var response = await _httpClient.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    Logger.LogWarning($"DuckDuckGo search returned HTTP {(int)response.StatusCode}");
                    return results;
                }

                var html = await response.Content.ReadAsStringAsync(ct);
                results = ParseResults(html, maxResults);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "DuckDuckGoSearchEngine");
            }

            return results;
        }

        private static List<WebSearchResult> ParseResults(string html, int max)
        {
            var results = new List<WebSearchResult>();
            var doc = new HtmlAgilityPack.HtmlDocument();
            doc.LoadHtml(html);

            var resultNodes = doc.DocumentNode.SelectNodes("//a[contains(@class, 'result__a')]");
            if (resultNodes == null) return results;

            int count = 0;
            foreach (var linkNode in resultNodes)
            {
                if (count >= max) break;

                var url = linkNode.GetAttributeValue("href", "");
                url = ExtractRealUrl(url);
                if (string.IsNullOrWhiteSpace(url)) continue;

                var title = WebUtility.HtmlDecode(linkNode.InnerText.Trim());
                if (string.IsNullOrWhiteSpace(title)) continue;

                var snippetNode = linkNode.SelectSingleNode("./following::a[contains(@class, 'result__snippet')][1]");
                var snippet = snippetNode != null ? WebUtility.HtmlDecode(snippetNode.InnerText.Trim()) : string.Empty;

                results.Add(new WebSearchResult
                {
                    Title = title,
                    Url = url,
                    Snippet = snippet,
                    Source = "DuckDuckGo",
                    RelevanceScore = 1.0 - (count * 0.1)
                });
                count++;
            }

            return results;
        }

        private static string ExtractRealUrl(string wrapped)
        {
            if (string.IsNullOrWhiteSpace(wrapped)) return string.Empty;
            var idx = wrapped.IndexOf("uddg=", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return wrapped;
            var start = idx + 5;
            var amp = wrapped.IndexOf('&', start);
            var encoded = amp < 0 ? wrapped[start..] : wrapped[start..amp];
            try { return Uri.UnescapeDataString(encoded); }
            catch { return wrapped; }
        }
    }

    public sealed class SimpleWebFetcher : IWebFetcher
    {
        private static readonly HttpClient _httpClient = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };

        public async Task<string> FetchAsync(string url, CancellationToken ct = default)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Nova/1.0");
                request.Headers.Add("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
                request.Headers.Add("Accept-Language", "en-US,en;q=0.9");

                using var response = await _httpClient.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync(ct);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"SimpleWebFetcher.FetchAsync({url})");
                throw;
            }
        }

        public async Task<byte[]> FetchBytesAsync(string url, CancellationToken ct = default)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Nova/1.0");

                using var response = await _httpClient.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsByteArrayAsync(ct);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"SimpleWebFetcher.FetchBytesAsync({url})");
                throw;
            }
        }
    }

    public sealed class WebResearchPipeline : IWebResearchPipeline
    {
        private readonly ISearchEngine _searchEngine;
        private readonly IWebFetcher _fetcher;
        private readonly IHtmlProcessor _processor;
        private readonly IAiRouter _aiRouter;

        public WebResearchPipeline(
            ISearchEngine searchEngine,
            IWebFetcher fetcher,
            IHtmlProcessor processor,
            IAiRouter aiRouter)
        {
            _searchEngine = searchEngine;
            _fetcher = fetcher;
            _processor = processor;
            _aiRouter = aiRouter;
        }

        public async Task<ResearchResult> ResearchAsync(string query, int maxSources = 5, CancellationToken ct = default)
        {
            var result = new ResearchResult { Query = query };

            try
            {
                var searchResults = await _searchEngine.SearchAsync(query, maxSources, ct);
                result.Sources = searchResults;

                if (searchResults.Count == 0)
                {
                    result.ErrorMessage = "No search results found.";
                    return result;
                }

                var extractedContents = new List<ExtractedContent>();
                var semaphore = new SemaphoreSlim(3);

                var fetchTasks = searchResults.Select(async sr =>
                {
                    await semaphore.WaitAsync(ct);
                    try
                    {
                        var html = await _fetcher.FetchAsync(sr.Url, ct);
                        var content = _processor.Process(html, sr.Url);
                        content.Source = sr.Source;
                        return content;
                    }
                    catch (Exception ex)
                    {
                        Logger.LogWarning($"Failed to fetch {sr.Url}: {ex.Message}");
                        return new ExtractedContent { Url = sr.Url, MainContent = $"Fetch failed: {ex.Message}", ExtractionMethod = "error" };
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                });

                extractedContents.AddRange(await Task.WhenAll(fetchTasks));
                result.ExtractedContents = extractedContents.Where(c => !string.IsNullOrWhiteSpace(c.MainContent) && !c.MainContent.StartsWith("Fetch failed")).ToList();

                if (result.ExtractedContents.Count == 0)
                {
                    result.ErrorMessage = "Could not extract content from any source.";
                    return result;
                }

                result.SynthesizedAnswer = await SynthesizeAnswerAsync(query, result.ExtractedContents, ct);
                result.Citations = GenerateCitations(result.ExtractedContents);
                result.IsComplete = true;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "WebResearchPipeline");
                result.ErrorMessage = ex.Message;
            }

            return result;
        }

        private async Task<string> SynthesizeAnswerAsync(string query, IReadOnlyList<ExtractedContent> contents, CancellationToken ct)
        {
            var context = string.Join("\n\n---\n\n", contents.Select((c, i) =>
                $"[Source {i + 1}: {c.Title} ({c.Url})]\n{c.MainContent.Substring(0, Math.Min(3000, c.MainContent.Length))}"));

            var prompt = $@"You are a research assistant. Synthesize a comprehensive answer to the query based on the provided sources.

Query: {query}

Sources:
{context}

Instructions:
- Provide a clear, well-structured answer
- Cite sources using [Source N] format
- Note any conflicting information
- If sources don't fully answer, say what's missing
- Be concise but thorough";

            var analysis = new IntentAnalysis(
                IntentCategory.Reasoning,
                ModelCapability.Reasoning | ModelCapability.Research | ModelCapability.Summarization,
                confidence: 0.9,
                notes: "web research synthesis");

            try
            {
                var routerResult = await _aiRouter.RouteAsync(analysis, prompt, Array.Empty<ConversationTurn>(), ct);
                return routerResult.Reply;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "WebResearchPipeline.SynthesizeAnswerAsync");
                return $"Research completed but synthesis failed: {ex.Message}\n\nRaw sources:\n{context}";
            }
        }

        private static List<string> GenerateCitations(IReadOnlyList<ExtractedContent> contents)
        {
            return contents.Select((c, i) => $"[Source {i + 1}] {c.Title} - {c.Url}").ToList();
        }
    }
}