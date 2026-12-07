using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core
{
    public sealed class WebSearchResult
    {
        public string Title { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string Snippet { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public double RelevanceScore { get; set; }
    }

    public sealed class ExtractedContent
    {
        public string Url { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string MainContent { get; set; } = string.Empty;
        public Dictionary<string, string> Metadata { get; set; } = new();
        public List<string> Headings { get; set; } = new();
        public List<string> Paragraphs { get; set; } = new();
        public List<TableData> Tables { get; set; } = new();
        public List<string> Links { get; set; } = new();
        public bool IsDynamicContent { get; set; }
        public string ExtractionMethod { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    public sealed class TableData
    {
        public List<string> Headers { get; set; } = new();
        public List<List<string>> Rows { get; set; } = new();
    }

    public interface ISearchEngine
    {
        string EngineName { get; }
        Task<IReadOnlyList<WebSearchResult>> SearchAsync(string query, int maxResults = 10, CancellationToken ct = default);
    }

    public interface IWebFetcher
    {
        Task<string> FetchAsync(string url, CancellationToken ct = default);
        Task<byte[]> FetchBytesAsync(string url, CancellationToken ct = default);
    }

    public interface IHtmlProcessor
    {
        ExtractedContent Process(string html, string baseUrl);
        ExtractedContent ProcessDynamic(string url);
    }

    public interface IWebResearchPipeline
    {
        Task<ResearchResult> ResearchAsync(string query, int maxSources = 5, CancellationToken ct = default);
    }

    public sealed class ResearchResult
    {
        public string Query { get; set; } = string.Empty;
        public IReadOnlyList<WebSearchResult> Sources { get; set; } = Array.Empty<WebSearchResult>();
        public IReadOnlyList<ExtractedContent> ExtractedContents { get; set; } = Array.Empty<ExtractedContent>();
        public string SynthesizedAnswer { get; set; } = string.Empty;
        public List<string> Citations { get; set; } = new();
        public bool IsComplete { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
    }
}