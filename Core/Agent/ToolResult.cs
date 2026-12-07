using System;
using System.Collections.Generic;

namespace Nova.Core.Agent
{
    /// <summary>
    /// What a tool returns to the agent. The agent doesn't care
    /// about return types per tool — it cares about: did this work?
    /// what's the observation? are there hints about what to do
    /// next? <see cref="ToolResult"/> standardizes all of that.
    /// </summary>
    public class ToolResult
    {
        public bool IsSuccess { get; }
        public string Summary { get; }
        public string? Details { get; }
        public IReadOnlyDictionary<string, object?> Data { get; }
        public string? SuggestedNextTool { get; }
        public IReadOnlyList<string> SuggestedNextParameters { get; }

        public ToolResult(
            bool isSuccess,
            string summary,
            string? details = null,
            IDictionary<string, object?>? data = null,
            string? suggestedNextTool = null,
            IReadOnlyList<string>? suggestedNextParameters = null)
        {
            IsSuccess = isSuccess;
            Summary = summary ?? string.Empty;
            Details = details;
            Data = (IReadOnlyDictionary<string, object?>)(data ?? new Dictionary<string, object?>());
            SuggestedNextTool = suggestedNextTool;
            SuggestedNextParameters = suggestedNextParameters ?? Array.Empty<string>();
        }

        public static ToolResult Ok(string summary, string? details = null, IDictionary<string, object?>? data = null)
            => new ToolResult(true, summary, details, data);

        public static ToolResult Failure(string summary, string? details = null, IDictionary<string, object?>? data = null)
            => new ToolResult(false, summary, details, data);

        public static ToolResult NeedsAnotherTool(string nextTool, IReadOnlyList<string> nextParameters, string summary, string? details = null)
            => new ToolResult(true, summary, details, suggestedNextTool: nextTool, suggestedNextParameters: nextParameters);

        public override string ToString() => IsSuccess ? $"OK: {Summary}" : $"FAIL: {Summary}";
    }
}
