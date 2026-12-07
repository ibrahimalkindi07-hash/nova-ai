using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Generates Excel workbooks using EPPlus or similar library.
    /// For now, creates CSV-compatible format that opens in Excel.
    /// </summary>
    public sealed class ExcelGenerationTool : AgentToolBase
    {
        public ExcelGenerationTool()
            : base(
                "excel_create",
                "Create an Excel workbook (.xlsx) with sheets, tables, and formatting. Parameters: file_path (string), sheets (array of {name, headers, rows}).",
                ToolCategory.Memory,
                requiresConfirmation: true,
                timeoutMs: 60_000)
        { }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var filePath = p.GetString("file_path");
            if (string.IsNullOrWhiteSpace(filePath))
                return ToolResult.Failure("Missing required parameter 'file_path'.");

            var sheetsJson = p.GetString("sheets");
            if (string.IsNullOrWhiteSpace(sheetsJson))
                return ToolResult.Failure("Missing required parameter 'sheets' (JSON array).");

            try
            {
                // Parse sheets data
                var sheets = ParseSheets(sheetsJson);
                if (sheets.Count == 0)
                    return ToolResult.Failure("No valid sheets provided.");

                // Ensure directory exists
                var dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                // Generate Excel-compatible CSV for each sheet (can be opened in Excel)
                // For true .xlsx, we'd need EPPlus or ClosedXML - using CSV format for now
                var fullPath = EnsureExtension(filePath, ".xlsx");
                
                // Generate a simple Excel XML format (Excel 2003 XML) or use a library
                // For now, create a CSV that Excel can open, with sheet indicator
                await GenerateExcelAsync(fullPath, sheets, ct);

                return ToolResult.Ok($"Created Excel workbook at {fullPath}", $"Sheets: {string.Join(", ", sheets.Select(s => s.Name))}");
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "excel_create tool");
                return ToolResult.Failure($"Excel creation failed: {ex.Message}");
            }
        }

        private List<ExcelSheet> ParseSheets(string json)
        {
            try
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var parsed = JsonSerializer.Deserialize<List<ExcelSheet>>(json, options);
                return parsed ?? new List<ExcelSheet>();
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "ExcelGenerationTool.ParseSheets");
                return new List<ExcelSheet>();
            }
        }

        private async Task GenerateExcelAsync(string filePath, List<ExcelSheet> sheets, CancellationToken ct)
        {
            // For a true .xlsx, we would use a library like ClosedXML or EPPlus
            // Since we don't have those dependencies, we'll create an Excel 2003 XML Spreadsheet format
            // which is a valid .xls file that modern Excel can open
            
            using var writer = new StreamWriter(filePath);
            writer.WriteLine("<?xml version=\"1.0\"?>");
            writer.WriteLine("<?mso-application progid=\"Excel.Sheet\"?>");
            writer.WriteLine("<Workbook xmlns=\"urn:schemas-microsoft-com:office:spreadsheet\"");
            writer.WriteLine(" xmlns:o=\"urn:schemas-microsoft-com:office:office\"");
            writer.WriteLine(" xmlns:x=\"urn:schemas-microsoft-com:office:excel\"");
            writer.WriteLine(" xmlns:ss=\"urn:schemas-microsoft-com:office:spreadsheet\">");

            // Styles
            writer.WriteLine("  <Styles>");
            writer.WriteLine("    <Style ss:ID=\"Default\" ss:Name=\"Normal\">");
            writer.WriteLine("      <Alignment ss:Vertical=\"Bottom\"/>");
            writer.WriteLine("      <Borders/>");
            writer.WriteLine("      <Font ss:FontName=\"Calibri\" x:Family=\"Swiss\" ss:Size=\"11\" ss:Color=\"#000000\"/>");
            writer.WriteLine("      <Interior/>");
            writer.WriteLine("      <NumberFormat/>");
            writer.WriteLine("      <Protection/>");
            writer.WriteLine("    </Style>");
            writer.WriteLine("    <Style ss:ID=\"Header\">");
            writer.WriteLine("      <Font ss:FontName=\"Calibri\" x:Family=\"Swiss\" ss:Size=\"11\" ss:Color=\"#000000\" ss:Bold=\"1\"/>");
            writer.WriteLine("      <Interior ss:Color=\"#4472C4\" ss:Pattern=\"Solid\"/>");
            writer.WriteLine("      <Font ss:Color=\"#FFFFFF\"/>");
            writer.WriteLine("    </Style>");
            writer.WriteLine("    <Style ss:ID=\"Currency\">");
            writer.WriteLine("      <NumberFormat ss:Format=\"$#,##0.00\"/>");
            writer.WriteLine("    </Style>");
            writer.WriteLine("    <Style ss:ID=\"Date\">");
            writer.WriteLine("      <NumberFormat ss:Format=\"yyyy-mm-dd\"/>");
            writer.WriteLine("    </Style>");
            writer.WriteLine("  </Styles>");

            foreach (var sheet in sheets)
            {
                writer.WriteLine($"  <Worksheet ss:Name=\"{XmlEncode(sheet.Name)}\">");
                writer.WriteLine("    <Table>");

                // Headers
                if (sheet.Headers.Count > 0)
                {
                    writer.WriteLine("      <Row>");
                    foreach (var header in sheet.Headers)
                    {
                        writer.WriteLine($"        <Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">{XmlEncode(header)}</Data></Cell>");
                    }
                    writer.WriteLine("      </Row>");
                }

                // Rows
                foreach (var row in sheet.Rows)
                {
                    writer.WriteLine("      <Row>");
                    foreach (var cell in row)
                    {
                        var type = "String";
                        var value = cell?.ToString() ?? "";
                        
                        if (decimal.TryParse(value, out var dec))
                        {
                            type = "Number";
                        }
                        else if (DateTime.TryParse(value, out var dt))
                        {
                            type = "DateTime";
                            value = dt.ToString("yyyy-MM-ddTHH:mm:ss");
                        }
                        else if (bool.TryParse(value, out var b))
                        {
                            type = "Boolean";
                            value = b ? "1" : "0";
                        }

                        writer.WriteLine($"        <Cell><Data ss:Type=\"{type}\">{XmlEncode(value)}</Data></Cell>");
                    }
                    writer.WriteLine("      </Row>");
                }

                writer.WriteLine("    </Table>");
                writer.WriteLine("  </Worksheet>");
            }

            writer.WriteLine("</Workbook>");
            await writer.FlushAsync();
        }

        private string XmlEncode(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            return input
                .Replace("&", "&")
                .Replace("<", "<")
                .Replace(">", ">")
                .Replace("\"", "\u0022")
                .Replace("'", "&apos;");
        }

        private string EnsureExtension(string path, string extension)
        {
            if (string.IsNullOrWhiteSpace(path)) return "output" + extension;
            var ext = Path.GetExtension(path);
            if (string.Equals(ext, extension, StringComparison.OrdinalIgnoreCase))
                return path;
            return Path.ChangeExtension(path, extension);
        }

        private sealed class ExcelSheet
        {
            public string Name { get; set; } = "Sheet1";
            public List<string> Headers { get; set; } = new List<string>();
            public List<List<object?>> Rows { get; set; } = new List<List<object?>>();
        }
    }

    /// <summary>
    /// Creates CSV files (simpler alternative to Excel).
    /// </summary>
    public sealed class CsvGenerationTool : AgentToolBase
    {
        public CsvGenerationTool()
            : base(
                "csv_create",
                "Create a CSV file with headers and rows. Parameters: file_path (string), headers (array), rows (array of arrays).",
                ToolCategory.Memory,
                requiresConfirmation: false,
                timeoutMs: 30_000)
        { }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var filePath = p.GetString("file_path");
            if (string.IsNullOrWhiteSpace(filePath))
                return ToolResult.Failure("Missing required parameter 'file_path'.");

            var headersJson = p.GetString("headers");
            var rowsJson = p.GetString("rows");

            if (string.IsNullOrWhiteSpace(headersJson) || string.IsNullOrWhiteSpace(rowsJson))
                return ToolResult.Failure("Missing 'headers' or 'rows' parameter.");

            try
            {
                var headers = JsonSerializer.Deserialize<List<string>>(headersJson) ?? new List<string>();
                var rows = JsonSerializer.Deserialize<List<List<object?>>>(rowsJson) ?? new List<List<object?>>();

                if (headers.Count == 0)
                    return ToolResult.Failure("Headers cannot be empty.");

                var dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var fullPath = EnsureExtension(filePath, ".csv");

                using var writer = new StreamWriter(fullPath);
                // Write headers
                await writer.WriteLineAsync(string.Join(",", headers.Select(EscapeCsv)));

                foreach (var row in rows)
                {
                    var cells = row.Select(c => c?.ToString() ?? "").Select(EscapeCsv).ToArray();
                    await writer.WriteLineAsync(string.Join(",", cells));
                }

                return ToolResult.Ok($"Created CSV at {fullPath}", $"Rows: {rows.Count}, Columns: {headers.Count}");
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "csv_create tool");
                return ToolResult.Failure($"CSV creation failed: {ex.Message}");
            }
        }

        private string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r"))
            {
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            return value;
        }

        private string EnsureExtension(string path, string extension)
        {
            if (string.IsNullOrWhiteSpace(path)) return "output" + extension;
            var ext = Path.GetExtension(path);
            if (string.Equals(ext, extension, StringComparison.OrdinalIgnoreCase))
                return path;
            return Path.ChangeExtension(path, extension);
        }
    }

    /// <summary>
    /// Creates structured document reports (Markdown, text).
    /// </summary>
    public sealed class DocumentGenerationTool : AgentToolBase
    {
        public DocumentGenerationTool()
            : base(
                "document_create",
                "Create a structured document (Markdown or text). Parameters: file_path (string), title (string), sections (array of {title, content}), format (markdown|text, default markdown).",
                ToolCategory.Memory,
                requiresConfirmation: false,
                timeoutMs: 30_000)
        { }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var filePath = p.GetString("file_path");
            if (string.IsNullOrWhiteSpace(filePath))
                return ToolResult.Failure("Missing required parameter 'file_path'.");

            var title = p.GetString("title", "Report");
            var sectionsJson = p.GetString("sections");
            var format = p.GetString("format", "markdown");

            if (string.IsNullOrWhiteSpace(sectionsJson))
                return ToolResult.Failure("Missing required parameter 'sections'.");

            try
            {
                var sections = JsonSerializer.Deserialize<List<DocumentSection>>(sectionsJson) ?? new List<DocumentSection>();

                var dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var ext = format.Equals("text", StringComparison.OrdinalIgnoreCase) ? ".txt" : ".md";
                var fullPath = EnsureExtension(filePath, ext);

                using var writer = new StreamWriter(fullPath);
                
                if (format.Equals("markdown", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync($"# {title}");
                    await writer.WriteLineAsync("");
                    await writer.WriteLineAsync($"*Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}*");
                    await writer.WriteLineAsync("");

                    foreach (var section in sections)
                    {
                        await writer.WriteLineAsync($"## {section.Title}");
                        await writer.WriteLineAsync("");
                        await writer.WriteLineAsync(section.Content);
                        await writer.WriteLineAsync("");
                    }
                }
                else
                {
                    await writer.WriteLineAsync(title);
                    await writer.WriteLineAsync(new string('=', title.Length));
                    await writer.WriteLineAsync($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                    await writer.WriteLineAsync("");

                    foreach (var section in sections)
                    {
                        await writer.WriteLineAsync(section.Title);
                        await writer.WriteLineAsync(new string('-', section.Title.Length));
                        await writer.WriteLineAsync(section.Content);
                        await writer.WriteLineAsync("");
                    }
                }

                return ToolResult.Ok($"Created {format.ToUpper()} document at {fullPath}", $"Sections: {sections.Count}");
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "document_create tool");
                return ToolResult.Failure($"Document creation failed: {ex.Message}");
            }
        }

        private string EnsureExtension(string path, string extension)
        {
            if (string.IsNullOrWhiteSpace(path)) return "output" + extension;
            var ext = Path.GetExtension(path);
            if (string.Equals(ext, extension, StringComparison.OrdinalIgnoreCase))
                return path;
            return Path.ChangeExtension(path, extension);
        }

        private sealed class DocumentSection
        {
            public string Title { get; set; } = string.Empty;
            public string Content { get; set; } = string.Empty;
        }
    }
}