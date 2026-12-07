using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class HtmlProcessor : IHtmlProcessor
    {
        public ExtractedContent Process(string html, string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(html))
                return new ExtractedContent { Url = baseUrl, ExtractionMethod = "HtmlAgilityPack (empty)" };

            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var result = new ExtractedContent
            {
                Url = baseUrl,
                ExtractionMethod = "HtmlAgilityPack"
            };

            try
            {
                result.Title = ExtractTitle(doc);
                result.MainContent = ExtractMainContent(doc);
                result.Metadata = ExtractMetadata(doc);
                result.Headings = ExtractHeadings(doc);
                result.Paragraphs = ExtractParagraphs(doc);
                result.Tables = ExtractTables(doc);
                result.Links = ExtractLinks(doc, baseUrl);
                result.IsDynamicContent = DetectDynamicContent(doc, html);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "HtmlProcessor.Process");
                result.MainContent = $"Extraction error: {ex.Message}";
            }

            return result;
        }

        public ExtractedContent ProcessDynamic(string url)
        {
            return new ExtractedContent
            {
                Url = url,
                ExtractionMethod = "HtmlAgilityPack (dynamic - not implemented)",
                IsDynamicContent = true,
                MainContent = "Dynamic content extraction requires browser automation (Playwright/Puppeteer). Not implemented."
            };
        }

        private static string ExtractTitle(HtmlDocument doc)
        {
            var titleNode = doc.DocumentNode.SelectSingleNode("//title");
            if (titleNode != null)
                return WebUtility.HtmlDecode(titleNode.InnerText.Trim());

            var ogTitle = doc.DocumentNode.SelectSingleNode("//meta[@property='og:title']");
            if (ogTitle != null)
                return WebUtility.HtmlDecode(ogTitle.GetAttributeValue("content", "").Trim());

            var h1 = doc.DocumentNode.SelectSingleNode("//h1");
            if (h1 != null)
                return WebUtility.HtmlDecode(h1.InnerText.Trim());

            return string.Empty;
        }

        private static string ExtractMainContent(HtmlDocument doc)
        {
            var mainSelectors = new[]
            {
                "//main",
                "//article",
                "//*[@role='main']",
                "//*[contains(@class, 'content')]",
                "//*[contains(@class, 'post')]",
                "//*[contains(@class, 'article')]",
                "//*[contains(@id, 'content')]",
                "//*[contains(@id, 'main')]"
            };

            foreach (var selector in mainSelectors)
            {
                var node = doc.DocumentNode.SelectSingleNode(selector);
                if (node != null)
                {
                    var text = CleanText(node.InnerText);
                    if (text.Length > 200)
                        return text;
                }
            }

            var body = doc.DocumentNode.SelectSingleNode("//body");
            if (body != null)
            {
                RemoveNoiseNodes(body);
                return CleanText(body.InnerText);
            }

            return CleanText(doc.DocumentNode.InnerText);
        }

        private static void RemoveNoiseNodes(HtmlNode node)
        {
            var noiseSelectors = new[]
            {
                "//script", "//style", "//nav", "//header", "//footer",
                "//aside", "//*[contains(@class, 'nav')]", "//*[contains(@class, 'menu')]",
                "//*[contains(@class, 'sidebar')]", "//*[contains(@class, 'ad')]",
                "//*[contains(@class, 'advertisement')]", "//*[contains(@class, 'cookie')]",
                "//*[contains(@id, 'cookie')]", "//*[contains(@class, 'popup')]",
                "//*[contains(@class, 'modal')]", "//*[contains(@class, 'overlay')]"
            };

            foreach (var selector in noiseSelectors)
            {
                var nodes = node.SelectNodes(selector);
                if (nodes != null)
                {
                    foreach (var n in nodes)
                        n.Remove();
                }
            }
        }

        private static Dictionary<string, string> ExtractMetadata(HtmlDocument doc)
        {
            var metadata = new Dictionary<string, string>();

            var metaNodes = doc.DocumentNode.SelectNodes("//meta");
            if (metaNodes != null)
            {
                foreach (var meta in metaNodes)
                {
                    var name = meta.GetAttributeValue("name", "") ??
                              meta.GetAttributeValue("property", "") ??
                              meta.GetAttributeValue("itemprop", "");
                    var content = meta.GetAttributeValue("content", "");

                    if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(content))
                    {
                        metadata[name] = WebUtility.HtmlDecode(content.Trim());
                    }
                }
            }

            var canonical = doc.DocumentNode.SelectSingleNode("//link[@rel='canonical']");
            if (canonical != null)
                metadata["canonical"] = canonical.GetAttributeValue("href", "");

            return metadata;
        }

        private static List<string> ExtractHeadings(HtmlDocument doc)
        {
            var headings = new List<string>();
            var headingNodes = doc.DocumentNode.SelectNodes("//h1 | //h2 | //h3 | //h4 | //h5 | //h6");
            if (headingNodes != null)
            {
                foreach (var h in headingNodes)
                {
                    var text = CleanText(h.InnerText);
                    if (!string.IsNullOrWhiteSpace(text))
                        headings.Add(text);
                }
            }
            return headings;
        }

        private static List<string> ExtractParagraphs(HtmlDocument doc)
        {
            var paragraphs = new List<string>();
            var pNodes = doc.DocumentNode.SelectNodes("//p");
            if (pNodes != null)
            {
                foreach (var p in pNodes)
                {
                    var text = CleanText(p.InnerText);
                    if (text.Length > 50)
                        paragraphs.Add(text);
                }
            }
            return paragraphs.Take(50).ToList();
        }

        private static List<TableData> ExtractTables(HtmlDocument doc)
        {
            var tables = new List<TableData>();
            var tableNodes = doc.DocumentNode.SelectNodes("//table");
            if (tableNodes == null) return tables;

            foreach (var table in tableNodes.Take(10))
            {
                var tableData = new TableData();
                var headerRow = table.SelectSingleNode(".//thead/tr") ?? table.SelectSingleNode(".//tr[1]");
                if (headerRow != null)
                {
                    var headers = headerRow.SelectNodes(".//th | .//td");
                    if (headers != null)
                    {
                        tableData.Headers = headers.Select(h => CleanText(h.InnerText)).ToList();
                    }
                }

                var rows = table.SelectNodes(".//tbody/tr") ?? table.SelectNodes(".//tr[position()>1]");
                if (rows != null)
                {
                    foreach (var row in rows.Take(100))
                    {
                        var cells = row.SelectNodes(".//td | .//th");
                        if (cells != null)
                        {
                            tableData.Rows.Add(cells.Select(c => CleanText(c.InnerText)).ToList());
                        }
                    }
                }

                if (tableData.Headers.Count > 0 || tableData.Rows.Count > 0)
                    tables.Add(tableData);
            }
            return tables;
        }

        private static List<string> ExtractLinks(HtmlDocument doc, string baseUrl)
        {
            var links = new List<string>();
            var linkNodes = doc.DocumentNode.SelectNodes("//a[@href]");
            if (linkNodes != null)
            {
                foreach (var link in linkNodes.Take(100))
                {
                    var href = link.GetAttributeValue("href", "");
                    if (string.IsNullOrWhiteSpace(href)) continue;

                    try
                    {
                        var absolute = new Uri(new Uri(baseUrl), href).ToString();
                        var text = CleanText(link.InnerText);
                        if (!string.IsNullOrWhiteSpace(text))
                            links.Add($"{text} -> {absolute}");
                        else
                            links.Add(absolute);
                    }
                    catch
                    {
                        links.Add(href);
                    }
                }
            }
            return links.Distinct().ToList();
        }

        private static bool DetectDynamicContent(HtmlDocument doc, string rawHtml)
        {
            var indicators = new[]
            {
                "react", "vue", "angular", "next.js", "nuxt", "svelte",
                "data-reactroot", "ng-app", "v-app", "__NEXT_DATA__",
                "id=\"root\"", "id=\"app\"", "class=\"spa\"",
                "application/json", "webpack", "bundle.js"
            };

            var lowerHtml = rawHtml.ToLowerInvariant();
            return indicators.Any(i => lowerHtml.Contains(i));
        }

        private static string CleanText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            var decoded = WebUtility.HtmlDecode(text);
            var singleLine = Regex.Replace(decoded, @"\s+", " ");
            return singleLine.Trim();
        }
    }
}